using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using PomodoroGlass.Core.IPC;

namespace PomodoroGlass.Service;

public sealed class PipeServerWorker : BackgroundService
{
    private readonly ILogger<PipeServerWorker> _logger;
    private readonly HostsFileEditor _hostsEditor = new();
    private readonly FirewallBlocker _firewallBlocker = new();
    private readonly BrowserDohManager _dohManager = new();
    private readonly SemaphoreSlim _operationLock = new(1, 1);

    public PipeServerWorker(ILogger<PipeServerWorker> logger)
    {
        _logger = logger;
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // Fail-safe: clear any leftover block when the service starts.
        try
        {
            _hostsEditor.ClearBlock();
            _firewallBlocker.ClearBlock();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo limpiar el estado previo al iniciar el servicio.");
        }

        return base.StartAsync(cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        // Fail-safe: clear block when service stops.
        try
        {
            _hostsEditor.ClearBlock();
            _firewallBlocker.ClearBlock();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al limpiar el bloqueo al detener el servicio.");
        }

        return base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PomodoroGlassBlocker pipe server iniciado en \\\\.\\pipe\\{PipeName}", BlockerConstants.PipeName);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using NamedPipeServerStream pipeServer = CreateSecurePipeServer();
                await pipeServer.WaitForConnectionAsync(stoppingToken).ConfigureAwait(false);
                await HandleClientAsync(pipeServer, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en el bucle del servidor Named Pipe.");
                await Task.Delay(500, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private static NamedPipeServerStream CreateSecurePipeServer()
    {
        PipeSecurity security = new();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            BlockerConstants.PipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Message,
            PipeOptions.Asynchronous,
            inBufferSize: 4096,
            outBufferSize: 4096,
            security);
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using StreamReader reader = new(pipe, Encoding.UTF8, leaveOpen: true);
        using StreamWriter writer = new(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

        string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        BlockerResponse response;
        try
        {
            BlockerRequest? request = JsonSerializer.Deserialize<BlockerRequest>(line);
            if (request is null)
            {
                response = BlockerResponse.Fail("Solicitud inválida.");
            }
            else
            {
                response = await ProcessRequestAsync(request, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error procesando comando IPC.");
            response = BlockerResponse.Fail(ex.Message);
        }

        string json = JsonSerializer.Serialize(response);
        await writer.WriteLineAsync(json).ConfigureAwait(false);
    }

    private async Task<BlockerResponse> ProcessRequestAsync(BlockerRequest request, CancellationToken ct)
    {
        await _operationLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            switch (request.Command)
            {
                case BlockerCommand.Ping:
                    return BlockerResponse.Ok("pong");

                case BlockerCommand.ApplyBlock:
                    // Resolve IPs & apply firewall rules BEFORE editing hosts file.
                    await _firewallBlocker.ApplyBlockAsync(request.Domains, ct).ConfigureAwait(false);
                    _hostsEditor.ApplyBlock(request.Domains);
                    return BlockerResponse.Ok();

                case BlockerCommand.ClearBlock:
                    _hostsEditor.ClearBlock();
                    _firewallBlocker.ClearBlock();
                    return BlockerResponse.Ok();

                case BlockerCommand.DisableBrowserDoh:
                    (bool allDisabled, List<string> affected) = _dohManager.DisableDohPolicies();
                    return new BlockerResponse
                    {
                        Success = true,
                        DohDisabledInAllInstalledBrowsers = allDisabled,
                        AffectedBrowsers = affected
                    };

                case BlockerCommand.GetBrowserDohStatus:
                    return new BlockerResponse
                    {
                        Success = true,
                        DohDisabledInAllInstalledBrowsers = _dohManager.IsDohDisabledInPolicies()
                    };

                default:
                    return BlockerResponse.Fail("Comando desconocido.");
            }
        }
        finally
        {
            _operationLock.Release();
        }
    }
}

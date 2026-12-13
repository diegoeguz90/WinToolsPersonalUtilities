using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ReunionNotesWin.Models;

namespace ReunionNotesWin.Services;

public sealed class AiSummaryService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static IReadOnlyList<string> AvailableTemplates { get; } = new[]
    {
        "Reunión General",
        "Resumen Ejecutivo + Tareas",
        "Nota de Voz / Ideas",
        "Entrevista / 1-a-1",
        "Clase / Conferencia"
    };

    public async Task<string> GenerateSummaryAsync(
        RecordingNote note,
        string templateName,
        AppSettings settings,
        CancellationToken ct = default)
    {
        if (note.Segments.Count == 0)
            throw new InvalidOperationException("La nota no tiene transcripción para resumir.");

        var transcriptBuilder = new StringBuilder();
        foreach (var seg in note.Segments)
        {
            transcriptBuilder.AppendLine($"[{seg.Start:mm\\:ss}] {seg.Speaker}: {seg.Text}");
        }

        string systemPrompt = BuildSystemPrompt(templateName);
        string userPrompt = $"Título: {note.Title}\nFecha: {note.CreatedAt:yyyy-MM-dd HH:mm}\nDuración: {note.Duration:hh\\:mm\\:ss}\n\nTranscripción:\n{transcriptBuilder}";

        return settings.AiProvider switch
        {
            AiProviderType.LocalOllama => await CallOllamaAsync(settings, systemPrompt, userPrompt, ct),
            AiProviderType.OpenAiCompatible => await CallOpenAiCompatibleAsync(settings, systemPrompt, userPrompt, ct),
            AiProviderType.Gemini => await CallGeminiAsync(settings, systemPrompt, userPrompt, ct),
            _ => throw new NotSupportedException($"Proveedor IA no soportado: {settings.AiProvider}")
        };
    }

    private static string BuildSystemPrompt(string templateName)
    {
        string specific = templateName switch
        {
            "Resumen Ejecutivo + Tareas" =>
                "Genera un Resumen Ejecutivo muy conciso (3-5 líneas), seguido de 'Decisiones Clave' y una lista de 'Action Items / Tareas' con responsable si se menciona.",
            "Nota de Voz / Ideas" =>
                "Organiza las ideas expresadas en puntos claros y accionables, corrigiendo muletillas y extrayendo un título sugerido al inicio.",
            "Entrevista / 1-a-1" =>
                "Resume los temas principales tratados, puntos de vista de cada participante (Tú vs Remoto) y próximos pasos acordados.",
            "Clase / Conferencia" =>
                "Crea apuntes estructurados con conceptos clave, definiciones importantes y un resumen final de repaso.",
            _ =>
                "Crea una minuta de reunión clara en Markdown con: 1) Resumen breve, 2) Puntos clave discutidos, 3) Acuerdos y próximos pasos."
        };

        return $"Eres un asistente experto en toma de notas de reuniones. Responde en el mismo idioma principal de la transcripción usando Markdown limpio. {specific}";
    }

    private static async Task<string> CallOllamaAsync(
        AppSettings settings,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        string baseUrl = settings.AiEndpoint.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "http://localhost:11434";

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(settings.AiModel) ? "llama3.2" : settings.AiModel,
            stream = false,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/chat")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        using var res = await Http.SendAsync(req, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException($"Error Ollama ({(int)res.StatusCode}): {body}");

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("message", out var msg) &&
            msg.TryGetProperty("content", out var content))
        {
            return content.GetString()?.Trim() ?? string.Empty;
        }

        throw new InvalidOperationException("Respuesta inesperada de Ollama.");
    }

    private static async Task<string> CallOpenAiCompatibleAsync(
        AppSettings settings,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        string baseUrl = settings.AiEndpoint.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "https://api.openai.com/v1";
        string url = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(settings.AiModel) ? "gpt-4o-mini" : settings.AiModel,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            },
            temperature = 0.3
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(settings.AiApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.AiApiKey.Trim());
        }

        using var res = await Http.SendAsync(req, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException($"Error API ({(int)res.StatusCode}): {body}");

        using var doc = JsonDocument.Parse(body);
        var choices = doc.RootElement.GetProperty("choices");
        if (choices.GetArrayLength() > 0)
        {
            return choices[0].GetProperty("message").GetProperty("content").GetString()?.Trim() ?? string.Empty;
        }

        throw new InvalidOperationException("La API no devolvió opciones de respuesta.");
    }

    private static async Task<string> CallGeminiAsync(
        AppSettings settings,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(settings.AiApiKey))
            throw new InvalidOperationException("Se requiere una API Key de Gemini en Ajustes.");

        string model = string.IsNullOrWhiteSpace(settings.AiModel) ? "gemini-2.5-flash" : settings.AiModel.Trim();
        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(settings.AiApiKey.Trim())}";

        var payload = new
        {
            system_instruction = new { parts = new[] { new { text = systemPrompt } } },
            contents = new[]
            {
                new { parts = new[] { new { text = userPrompt } } }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        using var res = await Http.SendAsync(req, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException($"Error Gemini ({(int)res.StatusCode}): {body}");

        using var doc = JsonDocument.Parse(body);
        var candidates = doc.RootElement.GetProperty("candidates");
        if (candidates.GetArrayLength() > 0)
        {
            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            if (parts.GetArrayLength() > 0)
                return parts[0].GetProperty("text").GetString()?.Trim() ?? string.Empty;
        }

        throw new InvalidOperationException("Gemini no devolvió contenido.");
    }
}

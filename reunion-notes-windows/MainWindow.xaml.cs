using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ReunionNotesWin.Models;
using ReunionNotesWin.Services;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ReunionNotesWin;

public partial class MainWindow : Window
{
    private readonly NotesRepository _repository = new();
    private readonly DualAudioRecorder _recorder = new();
    private readonly WhisperTranscriptionService _whisper = new();
    private readonly AiSummaryService _aiSummary = new();
    private readonly GlobalHotkeyService _hotkeys = new();
    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private AppSettings _settings = new();
    private RecordingNote? _activeNote;
    private WinForms.NotifyIcon? _trayIcon;
    private CancellationTokenSource? _busyCts;
    private bool _isExpanded;
    private bool _isClosingApp;

    public ObservableCollection<RecordingNote> Notes { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;

        _uiTimer.Tick += UiTimer_Tick;
        _recorder.MicLevelChanged += level => Dispatcher.BeginInvoke(() => MicLevelBar.Value = level);
        _recorder.SystemLevelChanged += level => Dispatcher.BeginInvoke(() => SystemLevelBar.Value = level);
        _recorder.RecordingError += err => Dispatcher.BeginInvoke(() =>
            StatusText.Text = $"Error audio: {err}");
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = _repository.LoadSettings();
        Topmost = _settings.AlwaysOnTop;

        InitializeSettingsUi();
        LoadLibrary();
        InitializeTrayIcon();

        var hwnd = new WindowInteropHelper(this).Handle;
        _hotkeys.Register(hwnd);
        _hotkeys.ToggleRecordPressed += () => Dispatcher.Invoke(ToggleRecording);
        _hotkeys.ToggleMutePressed += () => Dispatcher.Invoke(ToggleMicMute);
    }

    private void InitializeTrayIcon()
    {
        Drawing.Icon? trayIcon = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
                trayIcon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        }
        catch { }

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = trayIcon ?? Drawing.SystemIcons.Application,
            Text = "ReunionNotes Win (Ctrl+Shift+R)",
            Visible = true
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Mostrar / Ocultar", null, (_, _) => Dispatcher.Invoke(ToggleWindowVisibility));
        menu.Items.Add("Grabar / Detener (Ctrl+Shift+R)", null, (_, _) => Dispatcher.Invoke(ToggleRecording));
        menu.Items.Add("Silenciar / Activar Mic (Ctrl+Shift+M)", null, (_, _) => Dispatcher.Invoke(ToggleMicMute));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => Dispatcher.Invoke(ExitApplication));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ToggleWindowVisibility);
    }

    private void ToggleWindowVisibility()
    {
        if (IsVisible) Hide();
        else
        {
            Show();
            Activate();
        }
    }

    private void InitializeSettingsUi()
    {
        // Dispositivos de audio
        var mics = DualAudioRecorder.GetCaptureDevices();
        MicDeviceCombo.ItemsSource = mics;
        MicDeviceCombo.DisplayMemberPath = "Name";
        MicDeviceCombo.SelectedValuePath = "Id";
        MicDeviceCombo.SelectedValue = !string.IsNullOrWhiteSpace(_settings.MicDeviceId)
            ? _settings.MicDeviceId
            : mics.FirstOrDefault(m => m.IsDefault)?.Id;

        var outputs = DualAudioRecorder.GetRenderDevices();
        OutputDeviceCombo.ItemsSource = outputs;
        OutputDeviceCombo.DisplayMemberPath = "Name";
        OutputDeviceCombo.SelectedValuePath = "Id";
        OutputDeviceCombo.SelectedValue = !string.IsNullOrWhiteSpace(_settings.OutputDeviceId)
            ? _settings.OutputDeviceId
            : outputs.FirstOrDefault(o => o.IsDefault)?.Id;

        // Whisper
        WhisperModelCombo.ItemsSource = Enum.GetValues<WhisperModelSize>();
        WhisperModelCombo.SelectedItem = _settings.WhisperModel;

        GpuBackendCombo.ItemsSource = Enum.GetValues<GpuBackendPreference>();
        GpuBackendCombo.SelectedItem = _settings.GpuBackend;

        LanguageCombo.ItemsSource = new[] { "auto", "es", "en", "pt", "fr", "de" };
        LanguageCombo.SelectedItem = _settings.Language;

        DiarizationCheck.IsChecked = _settings.EnableSpeakerDiarization;

        DataDirectoryBox.Text = _settings.DataDirectory;
        AudioPolicyCombo.ItemsSource = Enum.GetValues<AudioRetentionPolicy>();
        AudioPolicyCombo.SelectedItem = _settings.AudioPolicy;

        // Plantillas IA
        TemplateCombo.ItemsSource = AiSummaryService.AvailableTemplates;
        TemplateCombo.SelectedIndex = 0;

        // Proveedor IA
        AiProviderCombo.ItemsSource = Enum.GetValues<AiProviderType>();
        AiProviderCombo.SelectedItem = _settings.AiProvider;
        AiEndpointBox.Text = _settings.AiEndpoint;
        AiModelBox.Text = _settings.AiModel;
        AiApiKeyBox.Text = _settings.AiApiKey;

        AlwaysOnTopCheck.IsChecked = _settings.AlwaysOnTop;
        AutoTranscribeCheck.IsChecked = _settings.AutoTranscribeOnStop;
    }

    private void LoadLibrary()
    {
        Notes.Clear();
        foreach (var note in _repository.LoadAllNotes(_settings))
        {
            Notes.Add(note);
        }
        NotesLibraryList.ItemsSource = Notes;

        if (Notes.Count > 0)
        {
            SelectNote(Notes[0]);
        }
    }

    private void SelectNote(RecordingNote? note)
    {
        _activeNote = note;
        if (note == null)
        {
            NoteTitleBox.Text = "Sin grabación seleccionada";
            TranscriptList.ItemsSource = null;
            SummaryTextBox.Text = string.Empty;
            return;
        }

        NoteTitleBox.Text = note.Title;
        TranscriptList.ItemsSource = note.Segments;
        SummaryTextBox.Text = note.SummaryMarkdown;
        if (!string.IsNullOrWhiteSpace(note.SummaryTemplate) &&
            AiSummaryService.AvailableTemplates.Contains(note.SummaryTemplate))
        {
            TemplateCombo.SelectedItem = note.SummaryTemplate;
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void RecordButton_Click(object sender, RoutedEventArgs e) => ToggleRecording();

    private void MuteMicButton_Click(object sender, RoutedEventArgs e) => ToggleMicMute();

    private void MuteSystemButton_Click(object sender, RoutedEventArgs e)
    {
        _recorder.IsSystemMuted = !_recorder.IsSystemMuted;
        if (_recorder.IsSystemMuted)
        {
            MuteSystemLabel.Text = "🔇 PC MUTED";
            MuteSystemLabel.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            SystemLevelBar.Value = 0;
        }
        else
        {
            MuteSystemLabel.Text = "🔊 PC ON";
            MuteSystemLabel.Foreground = new SolidColorBrush(Color.FromRgb(59, 130, 246));
        }
    }

    private void ToggleMicMute()
    {
        _recorder.IsMicMuted = !_recorder.IsMicMuted;
        if (_recorder.IsMicMuted)
        {
            MuteMicLabel.Text = "🔇 MIC MUTED";
            MuteMicLabel.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            MicLevelBar.Value = 0;
        }
        else
        {
            MuteMicLabel.Text = "🎙 MIC ON";
            MuteMicLabel.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        }
    }

    private async void ToggleRecording()
    {
        if (!_recorder.IsRecording)
        {
            StartNewRecording();
        }
        else
        {
            await StopCurrentRecordingAsync();
        }
    }

    private void StartNewRecording()
    {
        try
        {
            var note = new RecordingNote
            {
                Title = $"Nota {DateTime.Now:dd/MM HH:mm}",
                CreatedAt = DateTime.Now,
                Status = "Grabando..."
            };

            string audioFolder = _repository.GetAudioFolder(_settings);
            string? micId = MicDeviceCombo.SelectedValue as string ?? _settings.MicDeviceId;
            string? outId = OutputDeviceCombo.SelectedValue as string ?? _settings.OutputDeviceId;

            _recorder.Start(audioFolder, note.Id, micId, outId);
            note.MicAudioPath = _recorder.CurrentMicPath;
            note.SystemAudioPath = _recorder.CurrentSystemPath;

            _activeNote = note;
            _uiTimer.Start();

            StatusLed.Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            StatusText.Text = "Grabando audio...";
            TimerText.Text = "00:00:00";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"No se pudo iniciar la grabación:\n{ex.Message}", "ReunionNotes Win", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task StopCurrentRecordingAsync()
    {
        _uiTimer.Stop();
        var duration = await _recorder.StopAsync();

        StatusLed.Fill = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        StatusText.Text = "Grabación guardada";

        if (_activeNote != null)
        {
            _activeNote.Duration = duration;
            _activeNote.Status = "Grabado";
            _repository.SaveNote(_activeNote, _settings);

            Notes.Insert(0, _activeNote);
            NotesLibraryList.SelectedItem = _activeNote;
            SelectNote(_activeNote);

            if (_settings.AutoTranscribeOnStop)
            {
                await TranscribeNoteAsync(_activeNote);
            }
        }
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (_recorder.IsRecording)
        {
            TimerText.Text = _recorder.Elapsed.ToString(@"hh\:mm\:ss");
        }
    }

    private async void TranscribeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeNote == null) return;
        await TranscribeNoteAsync(_activeNote);
    }

    private async Task TranscribeNoteAsync(RecordingNote note)
    {
        if (_recorder.IsRecording)
        {
            MessageBox.Show("Detén la grabación antes de transcribir.", "ReunionNotes Win");
            return;
        }

        _busyCts?.Cancel();
        _busyCts = new CancellationTokenSource();

        SetBusyState(true, "Preparando Whisper...");
        try
        {
            var progress = new Progress<string>(msg => StatusText.Text = msg);
            var (segments, backendUsed) = await _whisper.TranscribeDualTrackAsync(
                note.MicAudioPath,
                note.SystemAudioPath,
                _settings,
                progress,
                _busyCts.Token);

            note.Segments = segments;
            note.Status = $"Transcrito ({backendUsed})";
            _repository.SaveNote(note, _settings);
            _repository.ApplyAudioRetentionPolicy(note, _settings);

            if (_activeNote?.Id == note.Id)
            {
                TranscriptList.ItemsSource = null;
                TranscriptList.ItemsSource = note.Segments;
                MainTabs.SelectedIndex = 0;
            }

            StatusText.Text = $"Listo ({backendUsed}) • {segments.Count} segs";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Transcripción cancelada";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Error en transcripción";
            MessageBox.Show($"Error al transcribir con Whisper:\n{ex.Message}", "ReunionNotes Win", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async void SummarizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeNote == null) return;
        if (_activeNote.Segments.Count == 0)
        {
            MessageBox.Show("Primero transcribe la grabación antes de generar un resumen.", "ReunionNotes Win");
            return;
        }

        _busyCts?.Cancel();
        _busyCts = new CancellationTokenSource();

        string template = TemplateCombo.SelectedItem?.ToString() ?? "Reunión General";
        SetBusyState(true, $"Generando resumen ({_settings.AiProvider})...");

        try
        {
            string summary = await _aiSummary.GenerateSummaryAsync(_activeNote, template, _settings, _busyCts.Token);
            _activeNote.SummaryMarkdown = summary;
            _activeNote.SummaryTemplate = template;
            _activeNote.Status = "Resumido";
            _repository.SaveNote(_activeNote, _settings);

            SummaryTextBox.Text = summary;
            StatusText.Text = "Resumen IA completado";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Error al resumir";
            MessageBox.Show($"Error al generar resumen con IA:\n{ex.Message}", "ReunionNotes Win", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void SetBusyState(bool isBusy, string? message = null)
    {
        TranscribeButton.IsEnabled = !isBusy;
        SummarizeButton.IsEnabled = !isBusy;
        DownloadModelButton.IsEnabled = !isBusy;

        if (isBusy)
        {
            StatusLed.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            if (!string.IsNullOrWhiteSpace(message)) StatusText.Text = message;
        }
        else if (!_recorder.IsRecording)
        {
            StatusLed.Fill = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        }
    }

    private const double CollapsedWindowHeight = 104;
    private const double ExpandedWindowHeight = 524;

    private void ExpandButton_Click(object sender, RoutedEventArgs e)
    {
        _isExpanded = !_isExpanded;
        ExpandedPanel.Visibility = _isExpanded ? Visibility.Visible : Visibility.Collapsed;
        Height = _isExpanded ? ExpandedWindowHeight : CollapsedWindowHeight;
        ExpandButton.Content = _isExpanded ? "▲ Ocultar" : "▼ Notas";
    }

    private void MinimizeToTray_Click(object sender, RoutedEventArgs e) => Hide();

    private void CloseApp_Click(object sender, RoutedEventArgs e) => ExitApplication();

    private void ExitApplication()
    {
        _isClosingApp = true;
        Close();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_isClosingApp)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _uiTimer.Stop();
        _busyCts?.Cancel();
        _hotkeys.Dispose();
        _recorder.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
    }

    private void NoteTitleBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_activeNote == null) return;
        string newTitle = NoteTitleBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(newTitle) && newTitle != _activeNote.Title)
        {
            _activeNote.Title = newTitle;
            _repository.SaveNote(_activeNote, _settings);
            NotesLibraryList.Items.Refresh();
        }
    }

    private void SummaryTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_activeNote == null) return;
        if (SummaryTextBox.Text != _activeNote.SummaryMarkdown)
        {
            _activeNote.SummaryMarkdown = SummaryTextBox.Text;
            _repository.SaveNote(_activeNote, _settings);
        }
    }

    private void CopySummary_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(SummaryTextBox.Text))
        {
            Clipboard.SetText(SummaryTextBox.Text);
            StatusText.Text = "Resumen copiado al portapapeles";
        }
    }

    private void ExportMarkdown_Click(object sender, RoutedEventArgs e)
    {
        if (_activeNote == null) return;

        var dialog = new SaveFileDialog
        {
            Filter = "Markdown (*.md)|*.md|Texto (*.txt)|*.txt",
            FileName = $"{SanitizeFileName(_activeNote.Title)}.md"
        };

        if (dialog.ShowDialog() == true)
        {
            File.WriteAllText(dialog.FileName, NotesRepository.ExportToMarkdown(_activeNote));
            StatusText.Text = "Nota exportada";
        }
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "nota" : name;
    }

    private void NotesLibraryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NotesLibraryList.SelectedItem is RecordingNote selected)
        {
            SelectNote(selected);
        }
    }

    private void ExportAudio_Click(object sender, RoutedEventArgs e)
    {
        var note = NotesLibraryList.SelectedItem as RecordingNote ?? _activeNote;
        if (note == null || !note.HasAnyAudio)
        {
            MessageBox.Show("Esta nota no tiene archivos de audio disponibles.", "ReunionNotes Win");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "Audio WAV (*.wav)|*.wav",
            FileName = $"{SanitizeFileName(note.Title)}.wav"
        };

        if (dialog.ShowDialog() == true)
        {
            if (_repository.ExportAudioTo(note, dialog.FileName))
                StatusText.Text = "Audio exportado correctamente";
            else
                MessageBox.Show("No se pudo exportar el audio.", "ReunionNotes Win");
        }
    }

    private void DiscardAudio_Click(object sender, RoutedEventArgs e)
    {
        var note = NotesLibraryList.SelectedItem as RecordingNote ?? _activeNote;
        if (note == null || !note.HasAnyAudio)
        {
            MessageBox.Show("Esta nota ya no tiene archivos de audio.", "ReunionNotes Win");
            return;
        }

        if (MessageBox.Show($"¿Descartar los archivos de audio de '{note.Title}'? Se conservarán la transcripción y el resumen.",
            "ReunionNotes Win", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _repository.DiscardNoteAudio(note, _settings);
            StatusText.Text = "Audio descartado (texto conservado)";
        }
    }

    private void BrowseDataFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new WinForms.FolderBrowserDialog
        {
            Description = "Selecciona la carpeta donde guardar grabaciones, notas y modelos",
            SelectedPath = Directory.Exists(DataDirectoryBox.Text) ? DataDirectoryBox.Text : _settings.DataDirectory,
            UseDescriptionForTitle = true
        };

        if (dialog.ShowDialog() == WinForms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            DataDirectoryBox.Text = dialog.SelectedPath;
        }
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_settings.DataDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", _settings.DataDirectory) { UseShellExecute = true });
    }

    private void DeleteNote_Click(object sender, RoutedEventArgs e)
    {
        if (NotesLibraryList.SelectedItem is not RecordingNote selected) return;
        if (MessageBox.Show($"¿Eliminar '{selected.Title}' y sus audios?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            _repository.DeleteNote(selected, _settings);
            Notes.Remove(selected);
            SelectNote(Notes.FirstOrDefault());
        }
    }

    private async void DownloadModelButton_Click(object sender, RoutedEventArgs e)
    {
        ApplySettingsFromUi();
        _busyCts?.Cancel();
        _busyCts = new CancellationTokenSource();

        SetBusyState(true, "Verificando modelo...");
        try
        {
            var progress = new Progress<string>(msg => StatusText.Text = msg);
            await _whisper.EnsureModelDownloadedAsync(_settings, progress, _busyCts.Token);
            StatusText.Text = $"Modelo {_settings.WhisperModel} listo";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Error descargando modelo";
            MessageBox.Show($"No se pudo descargar el modelo:\n{ex.Message}", "ReunionNotes Win", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void AiProviderCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AiProviderCombo.SelectedItem is not AiProviderType provider) return;

        switch (provider)
        {
            case AiProviderType.LocalOllama:
                if (string.IsNullOrWhiteSpace(AiEndpointBox.Text) || AiEndpointBox.Text.Contains("openai") || AiEndpointBox.Text.Contains("googleapis"))
                    AiEndpointBox.Text = "http://localhost:11434";
                if (string.IsNullOrWhiteSpace(AiModelBox.Text) || AiModelBox.Text.StartsWith("gpt") || AiModelBox.Text.StartsWith("gemini"))
                    AiModelBox.Text = "llama3.2";
                break;
            case AiProviderType.OpenAiCompatible:
                if (AiEndpointBox.Text.Contains("11434"))
                    AiEndpointBox.Text = "https://api.openai.com/v1";
                if (AiModelBox.Text.StartsWith("llama") || AiModelBox.Text.StartsWith("gemini"))
                    AiModelBox.Text = "gpt-4o-mini";
                break;
            case AiProviderType.Gemini:
                AiEndpointBox.Text = "https://generativelanguage.googleapis.com";
                if (!AiModelBox.Text.StartsWith("gemini"))
                    AiModelBox.Text = "gemini-2.5-flash";
                break;
        }
    }

    private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        ApplySettingsFromUi();
        _repository.SaveSettings(_settings);
        Topmost = _settings.AlwaysOnTop;
        StatusText.Text = "Ajustes guardados";
    }

    private void ApplySettingsFromUi()
    {
        _settings.MicDeviceId = MicDeviceCombo.SelectedValue as string;
        _settings.OutputDeviceId = OutputDeviceCombo.SelectedValue as string;
        if (WhisperModelCombo.SelectedItem is WhisperModelSize size)
            _settings.WhisperModel = size;
        if (GpuBackendCombo.SelectedItem is GpuBackendPreference gpu)
            _settings.GpuBackend = gpu;
        if (LanguageCombo.SelectedItem is string lang)
            _settings.Language = lang;
        _settings.EnableSpeakerDiarization = DiarizationCheck.IsChecked == true;
        if (!string.IsNullOrWhiteSpace(DataDirectoryBox.Text))
            _settings.DataDirectory = DataDirectoryBox.Text.Trim();
        if (AudioPolicyCombo.SelectedItem is AudioRetentionPolicy policy)
            _settings.AudioPolicy = policy;
        if (AiProviderCombo.SelectedItem is AiProviderType provider)
            _settings.AiProvider = provider;

        _settings.AiEndpoint = AiEndpointBox.Text.Trim();
        _settings.AiModel = AiModelBox.Text.Trim();
        _settings.AiApiKey = AiApiKeyBox.Text.Trim();
        _settings.AlwaysOnTop = AlwaysOnTopCheck.IsChecked == true;
        _settings.AutoTranscribeOnStop = AutoTranscribeCheck.IsChecked == true;
    }
}

using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace VideoKioskSync_Player.ViewModels;

public partial class PlayerMediaItem : ObservableObject
{
    public string IndexLabel { get; set; } = "01";
    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string TypeLabel { get; set; } = "Vídeo";
}

public partial class MainPageViewModel : ObservableObject
{
    private static readonly Random Rng = new();

    public ObservableCollection<PlayerMediaItem> MediaFiles { get; } = new();

    [ObservableProperty]
    public partial PlayerMediaItem? SelectedMedia { get; set; }

    [ObservableProperty]
    public partial string PlayerTitle { get; set; } = $"VKS Player : {Environment.MachineName}";

    [ObservableProperty]
    public partial string NetworkSubtitle { get; set; } = "IP: 127.0.0.1:48899 · Host: Local";

    [ObservableProperty]
    public partial string PairingPin { get; set; } = "2847";

    [ObservableProperty]
    public partial string PlaybackStateText { get; set; } = "PARADO";

    [ObservableProperty]
    public partial string NowPlayingTitle { get; set; } = "Nenhuma mídia selecionada";

    [ObservableProperty]
    public partial string NowPlayingTime { get; set; } = "00:00 / 00:00";

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial string StartupStatusText { get; set; } = "Inicialização Desativada";

    [ObservableProperty]
    public partial string FolderPath { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);

    [ObservableProperty]
    public partial string MediaSummaryText { get; set; } = "0 mídias";

    [ObservableProperty]
    public partial bool IsDarkMode { get; set; }

    [ObservableProperty]
    public partial string StatusToast { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FooterTelemetry { get; set; } = "Monitor 1 · WinUI 3 Beta";

    public MainPageViewModel()
    {
        NetworkSubtitle = $"IP: {GetLocalIp()}:48899 · Host: {Environment.MachineName}";
        LoadFolder(FolderPath);
        UpdateDriveTelemetry();
    }

    private static string GetLocalIp()
    {
        try
        {
            foreach (var ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
            {
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                    return ip.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }

    private void UpdateDriveTelemetry()
    {
        try
        {
            string root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var di = new DriveInfo(root);
            double gb = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
            FooterTelemetry = $"Livre: {gb:F1} GB · WinUI 3 Beta";
        }
        catch { }
    }

    public void LoadFolder(string folder)
    {
        FolderPath = folder;
        MediaFiles.Clear();
        int idx = 1;
        int videos = 0;
        int images = 0;

        try
        {
            if (Directory.Exists(folder))
            {
                string[] exts = { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".png", ".jpg", ".jpeg" };
                foreach (string file in Directory.GetFiles(folder).OrderBy(f => f))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (!exts.Contains(ext)) continue;
                    bool isImg = ext == ".png" || ext == ".jpg" || ext == ".jpeg";
                    if (isImg) images++; else videos++;

                    MediaFiles.Add(new PlayerMediaItem
                    {
                        IndexLabel = idx.ToString("D2"),
                        Name = Path.GetFileName(file),
                        FullPath = file,
                        TypeLabel = isImg ? "Imagem" : "Vídeo"
                    });
                    idx++;
                }
            }
        }
        catch { }

        if (MediaFiles.Count == 0)
        {
            MediaFiles.Add(new PlayerMediaItem { IndexLabel = "01", Name = "TV Rumo 299.mp4", TypeLabel = "Vídeo" });
            MediaFiles.Add(new PlayerMediaItem { IndexLabel = "02", Name = "TV Rumo 300.mp4", TypeLabel = "Vídeo" });
            MediaFiles.Add(new PlayerMediaItem { IndexLabel = "03", Name = "TV Rumo 301.mp4", TypeLabel = "Vídeo" });
            videos = 3;
        }

        SelectedMedia = MediaFiles.LastOrDefault();
        if (SelectedMedia != null) NowPlayingTitle = SelectedMedia.Name;
        MediaSummaryText = $"{MediaFiles.Count} mídias ({videos} vídeos, {images} imagens)";
    }

    [RelayCommand]
    private void Play()
    {
        PlaybackStateText = "REPRODUZINDO";
        if (SelectedMedia != null) NowPlayingTitle = SelectedMedia.Name;
        ProgressValue = 45;
        NowPlayingTime = "00:16 / 00:35";
        StatusToast = $"Reproduzindo: {NowPlayingTitle}";
    }

    [RelayCommand]
    private void Pause()
    {
        PlaybackStateText = "PAUSADO";
        StatusToast = "Reprodução pausada.";
    }

    [RelayCommand]
    private void Stop()
    {
        PlaybackStateText = "PARADO";
        ProgressValue = 0;
        NowPlayingTime = "00:00 / 00:00";
        StatusToast = "Reprodução parada.";
    }

    [RelayCommand]
    private void GeneratePin()
    {
        PairingPin = Rng.Next(1000, 9999).ToString();
        StatusToast = $"Novo PIN gerado: {PairingPin}";
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDarkMode = !IsDarkMode;
        MainWindow.CurrentInstance?.SetTheme(IsDarkMode);
        StatusToast = IsDarkMode ? "Tema Escuro ativado." : "Tema Claro ativado.";
    }
}

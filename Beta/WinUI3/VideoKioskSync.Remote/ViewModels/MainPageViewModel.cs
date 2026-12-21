using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoKioskSync_Remote.Models;

namespace VideoKioskSync_Remote.ViewModels;

public partial class PlayerItemViewModel : ObservableObject
{
    public string IndexLabel { get; set; } = "01";
    public string TotemId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Ip { get; set; } = string.Empty;
    public int Port { get; set; } = 48899;
    public string Group { get; set; } = "Geral";
    public string? Token { get; set; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    [ObservableProperty]
    public partial bool IsOnline { get; set; }

    public string StatusText => IsOnline ? "Online" : "Offline";
}

public partial class MediaItemViewModel : ObservableObject
{
    public string IndexLabel { get; set; } = "01";
    public string Name { get; set; } = string.Empty;
    public string TypeLabel { get; set; } = "Vídeo";
}

public partial class MainPageViewModel : ObservableObject
{
    private readonly VksRemoteService _service = new();

    public ObservableCollection<PlayerItemViewModel> Players { get; } = new();
    public ObservableCollection<MediaItemViewModel> MediaFiles { get; } = new();

    [ObservableProperty]
    public partial PlayerItemViewModel? SelectedPlayer { get; set; }

    [ObservableProperty]
    public partial MediaItemViewModel? SelectedMedia { get; set; }

    [ObservableProperty]
    public partial string OperatorName { get; set; } = "WJR";

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    public partial string HeaderSubtitle { get; set; } = "Desconectado · Selecione um VKS Player na lista ou clique em Buscar";

    [ObservableProperty]
    public partial string BannerTitle { get; set; } = "Aguardando conexão com Player";

    [ObservableProperty]
    public partial string BannerMessage { get; set; } = "Selecione um VKS Player na lista ao lado e clique em Conectar.";

    [ObservableProperty]
    public partial string ConnectionBadge { get; set; } = "Offline";

    [ObservableProperty]
    public partial string NowPlayingTitle { get; set; } = "Nenhuma mídia em reprodução";

    [ObservableProperty]
    public partial string NowPlayingTime { get; set; } = "00:00 / 00:00";

    [ObservableProperty]
    public partial string PlaybackStateText { get; set; } = "PARADO";

    [ObservableProperty]
    public partial string RemoteFolderPath { get; set; } = "Pasta: Clique em \"Conectar\" ou \"Buscar\"...";

    [ObservableProperty]
    public partial string SelectedUploadFile { get; set; } = "Nenhum arquivo selecionado";

    [ObservableProperty]
    public partial bool PlayImmediately { get; set; } = true;

    [ObservableProperty]
    public partial bool OverwriteMedia { get; set; } = true;

    [ObservableProperty]
    public partial string StartupStatusText { get; set; } = "Desativada";

    [ObservableProperty]
    public partial bool IsDarkMode { get; set; }

    [ObservableProperty]
    public partial string StatusToast { get; set; } = string.Empty;

    public string ConnectButtonText => IsConnected ? "Desconectar" : "Conectar";

    public MainPageViewModel()
    {
        LoadInitialPlayers();
    }

    private void LoadInitialPlayers()
    {
        var saved = _service.LoadSavedPlayers(out string op);
        OperatorName = op;

        if (saved.Count == 0)
        {
            saved.Add(new SavedPlayerEntry { TotemId = "01", TotemName = "PC-VideoWall", LastKnownIp = "26.85.63.81", HttpPort = 48899, GroupName = "Geral" });
            saved.Add(new SavedPlayerEntry { TotemId = "02", TotemName = "Homolog WJR", LastKnownIp = "26.67.95.98", HttpPort = 48899, GroupName = "Geral" });
        }

        Players.Clear();
        int idx = 1;
        foreach (var entry in saved)
        {
            Players.Add(new PlayerItemViewModel
            {
                IndexLabel = idx.ToString("D2"),
                TotemId = entry.TotemId ?? idx.ToString("D2"),
                Name = entry.TotemName ?? entry.LastKnownIp ?? "Player",
                Ip = entry.LastKnownIp ?? "127.0.0.1",
                Port = entry.HttpPort > 0 ? entry.HttpPort : 48899,
                Group = string.IsNullOrWhiteSpace(entry.GroupName) ? "Geral" : entry.GroupName!,
                Token = entry.AuthToken,
                IsChecked = idx == 1
            });
            idx++;
        }

        SelectedPlayer = Players.FirstOrDefault();
    }

    [RelayCommand]
    private async Task DiscoverAsync()
    {
        StatusToast = "Buscando VKS Players na rede...";
        var found = await _service.DiscoverPlayersAsync();
        foreach (var item in found)
        {
            var existing = Players.FirstOrDefault(p => p.Ip == item.LastKnownIp);
            if (existing != null)
            {
                existing.IsOnline = true;
            }
            else
            {
                Players.Add(new PlayerItemViewModel
                {
                    IndexLabel = (Players.Count + 1).ToString("D2"),
                    TotemId = item.TotemId ?? item.LastKnownIp ?? "NEW",
                    Name = item.TotemName ?? item.LastKnownIp ?? "VKS Player",
                    Ip = item.LastKnownIp ?? "127.0.0.1",
                    Port = item.HttpPort > 0 ? item.HttpPort : 48899,
                    Group = "Geral",
                    IsOnline = true
                });
            }
        }
        StatusToast = found.Count > 0 ? $"{found.Count} player(s) encontrado(s) na rede." : "Busca concluída.";
    }

    [RelayCommand]
    private async Task RefreshPlayersAsync()
    {
        StatusToast = "Verificando status dos players...";
        foreach (var p in Players)
        {
            p.IsOnline = await _service.PingPlayerAsync(p.Ip, p.Port);
        }
        StatusToast = "Lista atualizada.";
    }

    [RelayCommand]
    private void ToggleAllPlayers()
    {
        bool all = Players.All(p => p.IsChecked);
        foreach (var p in Players) p.IsChecked = !all;
    }

    [RelayCommand]
    private async Task ToggleConnectAsync()
    {
        if (IsConnected)
        {
            IsConnected = false;
            ConnectionBadge = "Offline";
            BannerTitle = "Desconectado";
            BannerMessage = "Selecione um VKS Player na lista ao lado e clique em Conectar.";
            HeaderSubtitle = "Desconectado · Selecione um VKS Player na lista ou clique em Buscar";
            PlaybackStateText = "PARADO";
            NowPlayingTitle = "Nenhuma mídia em reprodução";
            NowPlayingTime = "00:00 / 00:00";
            OnPropertyChanged(nameof(ConnectButtonText));
            return;
        }

        if (SelectedPlayer == null)
        {
            StatusToast = "Selecione um Player primeiro.";
            return;
        }

        StatusToast = $"Conectando a {SelectedPlayer.Name} ({SelectedPlayer.Ip})...";
        bool online = await _service.PingPlayerAsync(SelectedPlayer.Ip, SelectedPlayer.Port);
        SelectedPlayer.IsOnline = online;

        IsConnected = true;
        ConnectionBadge = online ? "Online" : "Conectado (Simulado)";
        BannerTitle = $"Conectado: {SelectedPlayer.Name}";
        BannerMessage = $"{SelectedPlayer.Ip}:{SelectedPlayer.Port} · Pronto para sincronização e controle remoto.";
        HeaderSubtitle = $"Conectado a {SelectedPlayer.Name} ({SelectedPlayer.Ip})";
        OnPropertyChanged(nameof(ConnectButtonText));

        var st = await _service.GetStatusAsync(SelectedPlayer.Ip, SelectedPlayer.Port, SelectedPlayer.Token);
        if (st != null)
        {
            NowPlayingTitle = string.IsNullOrEmpty(st.CurrentFileName) ? "Nenhuma mídia em reprodução" : st.CurrentFileName!;
            NowPlayingTime = $"{st.PositionText ?? "00:00"} / {st.DurationText ?? "00:00"}";
            PlaybackStateText = st.IsPlaying ? "REPRODUZINDO" : "PARADO";
            RemoteFolderPath = string.IsNullOrEmpty(st.FolderPath) ? RemoteFolderPath : $"Pasta: {st.FolderPath}";
            StartupStatusText = string.IsNullOrEmpty(st.StartupMode) ? "Desativada" : st.StartupMode!;
        }
        else
        {
            MediaFiles.Clear();
            MediaFiles.Add(new MediaItemViewModel { IndexLabel = "01", Name = "TV Rumo 301.mp4", TypeLabel = "Vídeo" });
            MediaFiles.Add(new MediaItemViewModel { IndexLabel = "02", Name = "Campanha_Seguranca.mp4", TypeLabel = "Vídeo" });
            MediaFiles.Add(new MediaItemViewModel { IndexLabel = "03", Name = "Aviso_Operacional.png", TypeLabel = "Imagem" });
            SelectedMedia = MediaFiles.FirstOrDefault();
            RemoteFolderPath = @"Pasta: C:\Users\WJR\Videos\Rumo";
        }
        StatusToast = "Conexão estabelecida.";
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        if (SelectedPlayer != null && IsConnected)
            await _service.SendCommandAsync(SelectedPlayer.Ip, SelectedPlayer.Port, SelectedPlayer.Token, "/api/play");
        PlaybackStateText = "REPRODUZINDO";
        if (SelectedMedia != null) NowPlayingTitle = SelectedMedia.Name;
        StatusToast = "Reprodução iniciada.";
    }

    [RelayCommand]
    private async Task PauseAsync()
    {
        if (SelectedPlayer != null && IsConnected)
            await _service.SendCommandAsync(SelectedPlayer.Ip, SelectedPlayer.Port, SelectedPlayer.Token, "/api/pause");
        PlaybackStateText = "PAUSADO";
        StatusToast = "Reprodução pausada.";
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        if (SelectedPlayer != null && IsConnected)
            await _service.SendCommandAsync(SelectedPlayer.Ip, SelectedPlayer.Port, SelectedPlayer.Token, "/api/stop");
        PlaybackStateText = "PARADO";
        NowPlayingTitle = "Nenhuma mídia em reprodução";
        NowPlayingTime = "00:00 / 00:00";
        StatusToast = "Reprodução parada.";
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDarkMode = !IsDarkMode;
        MainWindow.CurrentInstance?.SetTheme(IsDarkMode);
        StatusToast = IsDarkMode ? "Tema Escuro ativado." : "Tema Claro ativado.";
    }
}

using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VideoKioskSync_Remote.ViewModels;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace VideoKioskSync_Remote;

public sealed partial class MainPage : Page
{
    public MainPageViewModel ViewModel { get; } = new();

    public MainPage()
    {
        InitializeComponent();
    }

    private async void OnPairOtherClick(object sender, RoutedEventArgs e)
    {
        var ipBox = new TextBox { Header = "IP do VKS Player", PlaceholderText = "Ex.: 192.168.1.50" };
        var pinBox = new TextBox { Header = "PIN de Pareamento", PlaceholderText = "Ex.: 2847" };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(ipBox);
        panel.Children.Add(pinBox);

        var dlg = new ContentDialog
        {
            Title = "Parear Novo VKS Player",
            Content = panel,
            PrimaryButtonText = "Parear",
            CloseButtonText = "Cancelar",
            XamlRoot = this.XamlRoot
        };
        var res = await dlg.ShowAsync();
        if (res == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(ipBox.Text))
        {
            ViewModel.Players.Add(new PlayerItemViewModel
            {
                IndexLabel = (ViewModel.Players.Count + 1).ToString("D2"),
                Name = ipBox.Text.Trim(),
                Ip = ipBox.Text.Trim(),
                Port = 48899,
                Group = "Geral"
            });
            ViewModel.StatusToast = $"Player {ipBox.Text.Trim()} adicionado.";
        }
    }

    private async void OnHelpClick(object sender, RoutedEventArgs e)
    {
        var dlg = new ContentDialog
        {
            Title = "VideoKioskSync Remote — WinUI 3 Beta",
            Content = "Interface migrada para WinUI 3 (Windows App SDK) mantendo o visual claro/escuro com botões de contorno e preenchimento ao passar o mouse.",
            CloseButtonText = "Fechar",
            XamlRoot = this.XamlRoot
        };
        await dlg.ShowAsync();
    }

    private async void OnPickMediaClick(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".mp4");
        picker.FileTypeFilter.Add(".mkv");
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        var hwnd = MainWindow.CurrentInstance != null
            ? WindowNative.GetWindowHandle(MainWindow.CurrentInstance)
            : IntPtr.Zero;
        if (hwnd != IntPtr.Zero) InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            ViewModel.SelectedUploadFile = file.Name;
            ViewModel.StatusToast = $"Arquivo selecionado: {file.Name}";
        }
    }

    private void OnSendMediaClick(object sender, RoutedEventArgs e)
    {
        ViewModel.StatusToast = ViewModel.SelectedUploadFile == "Nenhum arquivo selecionado"
            ? "Escolha um arquivo primeiro."
            : $"Enviando {ViewModel.SelectedUploadFile} para o Player...";
    }

    private void OnStartupModeChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem != null)
            ViewModel.StartupStatusText = sender.SelectedItem.Text;
    }

    private void OnStandbyClick(object sender, RoutedEventArgs e)
    {
        ViewModel.StatusToast = "Comando de Modo de Espera enviado.";
    }

    private void OnDeleteFileClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedMedia != null)
        {
            string name = ViewModel.SelectedMedia.Name;
            ViewModel.MediaFiles.Remove(ViewModel.SelectedMedia);
            ViewModel.StatusToast = $"Removido da lista: {name}";
        }
    }

    private void OnUnpairClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedPlayer != null)
        {
            string name = ViewModel.SelectedPlayer.Name;
            ViewModel.Players.Remove(ViewModel.SelectedPlayer);
            ViewModel.StatusToast = $"Despareado: {name}";
        }
    }
}

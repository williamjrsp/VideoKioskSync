using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VideoKioskSync_Player.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace VideoKioskSync_Player;

public sealed partial class MainPage : Page
{
    public MainPageViewModel ViewModel { get; } = new();

    public MainPage()
    {
        InitializeComponent();
    }

    private void OnStartupModeChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem != null)
            ViewModel.StartupStatusText = sender.SelectedItem.Text;
    }

    private async void OnPickFolderClick(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var hwnd = MainWindow.CurrentInstance != null
            ? WindowNative.GetWindowHandle(MainWindow.CurrentInstance)
            : IntPtr.Zero;
        if (hwnd != IntPtr.Zero) InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            ViewModel.LoadFolder(folder.Path);
            ViewModel.StatusToast = $"Pasta carregada: {folder.Name}";
        }
    }

    private void OnCopyPinClick(object sender, RoutedEventArgs e)
    {
        var dp = new DataPackage();
        dp.SetText(ViewModel.PairingPin);
        Clipboard.SetContent(dp);
        ViewModel.StatusToast = $"PIN {ViewModel.PairingPin} copiado!";
    }

    private void OnDeleteMediaClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedMedia != null)
        {
            string name = ViewModel.SelectedMedia.Name;
            ViewModel.MediaFiles.Remove(ViewModel.SelectedMedia);
            ViewModel.StatusToast = $"Removido da fila: {name}";
        }
    }

    private async void OnQuickNoticeClick(object sender, RoutedEventArgs e)
    {
        var box = new TextBox { Header = "Mensagem do Aviso Rápido", PlaceholderText = "Digite o aviso para exibir na tela..." };
        var dlg = new ContentDialog
        {
            Title = "Aviso Rápido",
            Content = box,
            PrimaryButtonText = "Exibir",
            CloseButtonText = "Cancelar",
            XamlRoot = this.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            ViewModel.StatusToast = $"Aviso exibido: {box.Text.Trim()}";
        }
    }

    private void OnStandbyClick(object sender, RoutedEventArgs e)
    {
        ViewModel.StatusToast = "Modo de Espera alternado.";
    }
}

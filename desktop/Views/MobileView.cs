using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class MobileView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly Action _enterPhoneOnly;
    private readonly Action<string, string, string, Action, bool> _confirm;

    private MobileInfoResponse? _mobileInfo;
    private DevicesResponse? _devices;
    private InviteResponse? _currentInvite;
    private byte[]? _qrBytes;
    private string? _selectedIp;
    private string? _pairUrl;
    private TextBlock? _qrExpiryText;
    private readonly System.Windows.Threading.DispatcherTimer _expiryTimer;

    public MobileView(
        RoutineApiClient api,
        Action enterPhoneOnly,
        Action<string, string, string, Action, bool> confirm)
    {
        _api = api;
        _enterPhoneOnly = enterPhoneOnly;
        _confirm = confirm;

        _expiryTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _expiryTimer.Tick += (_, _) => UpdateQrExpiryLabel();

        _api.DevicesChanged += OnDevicesChanged;
        Unloaded += (_, _) =>
        {
            _api.DevicesChanged -= OnDevicesChanged;
            _expiryTimer.Stop();
        };

        _ = RefreshAsync();
    }

    private void UpdateQrExpiryLabel()
    {
        if (_qrExpiryText is null || _currentInvite is null) return;
        var leftSec = (int)Math.Max(0, (_currentInvite.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000);
        if (leftSec <= 0)
        {
            _qrExpiryText.Text = "convite expirado — gere um novo qr";
            _qrExpiryText.Foreground = UiFactory.Brush("WarnBrush");
            _expiryTimer.Stop();
        }
        else
        {
            _qrExpiryText.Text = $"expira em {TrainingEngine.FormatSeconds(leftSec)}";
            _qrExpiryText.Foreground = UiFactory.Brush("AccentBrush");
        }
    }

    private void OnDevicesChanged() => Dispatcher.Invoke(() => _ = RefreshDevicesOnlyAsync());

    private async Task RefreshAsync()
    {
        _mobileInfo = await _api.GetMobileInfoAsync();
        _devices = await _api.GetDevicesAsync();
        if (_selectedIp is null && _mobileInfo?.Networks.Count > 0)
            _selectedIp = _mobileInfo.Networks[0].Ip;
        Render();
    }

    private async Task RefreshDevicesOnlyAsync()
    {
        _devices = await _api.GetDevicesAsync();
        Render();
    }

    private async Task GenerateQrAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedIp))
        {
            await RefreshAsync();
            if (string.IsNullOrWhiteSpace(_selectedIp))
            {
                ToastHub.Warn("nenhuma rede local (wi-fi/ethernet) detectada neste pc");
                return;
            }
        }
        _currentInvite = await _api.CreateInviteAsync();
        if (_currentInvite is null)
        {
            ToastHub.Warn(_api.LastMobileError ?? "não foi possível gerar o convite de pareamento");
            return;
        }
        _qrBytes = await _api.GetQrImageAsync(_selectedIp!, _currentInvite.Id);
        if (_qrBytes is null || _qrBytes.Length == 0)
        {
            ToastHub.Warn(_api.LastMobileError ?? "não foi possível gerar a imagem do qr code");
            return;
        }
        var port = _mobileInfo?.Port ?? 3000;
        _pairUrl = $"http://{_selectedIp}:{port}/#pair={_currentInvite.Token}";
        _expiryTimer.Start();
        ToastHub.Ok("qr code gerado (válido por 5 min)");
        Render();
    }

    private void Render()
    {
        var scroller = UiFactory.CreateCenteredPage(out var root);

        var phoneOnlyBtn = UiFactory.CreateButton("continuar somente no celular", _enterPhoneOnly);
        root.Children.Add(UiFactory.CreatePageHeader(
            "06", "mobile", "usar no celular",
            "pareie seu telefone pelo navegador na mesma rede wi-fi — sem instalar apk",
            phoneOnlyBtn));

        // 1. Painel de QR Code (centralizado)
        var qrSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        qrSp.Children.Add(new TextBlock
        {
            Text = "> gerar convite de pareamento (válido por 5 min)",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var networks = _mobileInfo?.Networks ?? [];
        if (networks.Count > 1)
        {
            var netCombo = new ComboBox
            {
                Width = 340,
                ItemsSource = networks.Select(n => $"{n.Name} ({n.Ip})").ToList(),
                SelectedIndex = Math.Max(0, networks.FindIndex(n => n.Ip == _selectedIp)),
                Margin = new Thickness(0, 0, 0, 12)
            };
            netCombo.SelectionChanged += (_, _) =>
            {
                if (netCombo.SelectedIndex >= 0 && netCombo.SelectedIndex < networks.Count)
                    _selectedIp = networks[netCombo.SelectedIndex].Ip;
            };
            qrSp.Children.Add(netCombo);
        }

        var genBtn = UiFactory.CreateButton("gerar código + qr de pareamento", () => _ = GenerateQrAsync(), "PrimaryButtonStyle");
        genBtn.HorizontalAlignment = HorizontalAlignment.Center;
        qrSp.Children.Add(genBtn);

        if (_currentInvite is not null && _qrBytes is not null)
        {
            var port = _mobileInfo?.Port ?? 3000;
            var shortUrl = $"http://{_selectedIp}:{port}";
            var rawCode = _currentInvite.PairCode ?? "";
            var formattedCode = rawCode.Length == 6 ? $"{rawCode[..3]} - {rawCode[3..]}" : rawCode;

            var sideBySide = new Grid { Margin = new Thickness(0, 20, 0, 4), MinWidth = 640 };
            sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Esquerda: Código estilo TV / Streaming
            var codePanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            codePanel.Children.Add(new TextBlock
            {
                Text = "> opção 1 · digite o código no celular",
                Style = UiFactory.StyleOf("EyebrowStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });

            codePanel.Children.Add(new Border
            {
                Background = UiFactory.Brush("BgDeepBrush"),
                BorderBrush = UiFactory.Brush("AccentBrush"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(28, 14, 28, 14),
                Margin = new Thickness(0, 0, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(formattedCode) ? "------" : formattedCode,
                    FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
                    FontSize = 54,
                    Foreground = UiFactory.Brush("AccentBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });

            codePanel.Children.Add(new TextBlock
            {
                Text = $"abra {shortUrl} no navegador do celular",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var copyShortBtn = UiFactory.CreateButton("copiar endereço", () =>
            {
                if (UiFactory.TryCopyToClipboard(shortUrl))
                    ToastHub.Ok("endereço copiado");
                else
                    ToastHub.Warn("não foi possível acessar a área de transferência");
            });
            copyShortBtn.HorizontalAlignment = HorizontalAlignment.Center;
            copyShortBtn.Margin = new Thickness(0, 0, 0, 10);
            codePanel.Children.Add(copyShortBtn);

            _qrExpiryText = new TextBlock
            {
                Style = UiFactory.StyleOf("EyebrowStyle"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            UpdateQrExpiryLabel();
            codePanel.Children.Add(_qrExpiryText);

            Grid.SetColumn(codePanel, 0);
            sideBySide.Children.Add(codePanel);

            // Direita: QR Code rápido
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(_qrBytes);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();

            var qrCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            qrCol.Children.Add(new TextBlock
            {
                Text = "> opção 2 · ou escaneie o qr",
                Style = UiFactory.StyleOf("EyebrowStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var qrBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiFactory.Brush("AccentBrush"),
                BorderThickness = new Thickness(2),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 10),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new Image
                {
                    Source = bmp,
                    Width = 220,
                    Height = 220
                }
            };
            RenderOptions.SetBitmapScalingMode(qrBorder.Child, BitmapScalingMode.NearestNeighbor);
            qrCol.Children.Add(qrBorder);

            if (!string.IsNullOrWhiteSpace(_pairUrl))
            {
                var copyUrlBtn = UiFactory.CreateButton("copiar link direto", () =>
                {
                    if (UiFactory.TryCopyToClipboard(_pairUrl))
                        ToastHub.Ok("link de pareamento copiado");
                    else
                        ToastHub.Warn("não foi possível acessar a área de transferência");
                });
                copyUrlBtn.HorizontalAlignment = HorizontalAlignment.Center;
                qrCol.Children.Add(copyUrlBtn);
            }

            Grid.SetColumn(qrCol, 2);
            sideBySide.Children.Add(qrCol);

            qrSp.Children.Add(sideBySide);

            qrSp.Children.Add(new TextBlock
            {
                Text = "dica: no navegador do celular, toque em \"adicionar à tela inicial\" para abrir em tela cheia como app.",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            });
        }

        root.Children.Add(UiFactory.CreateCard(qrSp, borderBrush: UiFactory.Brush("EdgeStrongBrush"), tacticalCorners: true));

        // 2. Pedidos Pendentes (Código 6 dígitos)
        var pending = _devices?.Pending ?? [];
        var pendSp = new StackPanel();
        var pendHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        pendHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pendHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pendHead.Children.Add(new TextBlock { Text = $"> pedidos de acesso ({pending.Count})", Style = UiFactory.StyleOf("EyebrowStyle"), VerticalAlignment = VerticalAlignment.Center });
        var refreshBtn = UiFactory.CreateButton("atualizar", () => _ = RefreshDevicesOnlyAsync());
        refreshBtn.Padding = new Thickness(8, 3, 8, 3);
        Grid.SetColumn(refreshBtn, 1);
        pendHead.Children.Add(refreshBtn);
        pendSp.Children.Add(pendHead);

        if (pending.Count == 0)
        {
            pendSp.Children.Add(new TextBlock { Text = "nenhum pedido aguardando aprovação.", Style = UiFactory.StyleOf("SecondaryTextStyle") });
        }
        else
        {
            foreach (var p in pending)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel();
                info.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold });
                info.Children.Add(new TextBlock
                {
                    Text = $"código: {p.Code}",
                    Foreground = UiFactory.Brush("AccentBrush"),
                    FontSize = 15,
                    FontWeight = FontWeights.Bold
                });
                row.Children.Add(info);

                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var approve = UiFactory.CreateButton("autorizar", async () =>
                {
                    await _api.DecideAccessRequestAsync(p.Id, true);
                    ToastHub.Ok($"aparelho '{p.Name}' autorizado");
                    await RefreshDevicesOnlyAsync();
                }, "PrimaryButtonStyle");
                var deny = UiFactory.CreateButton("recusar", async () =>
                {
                    await _api.DecideAccessRequestAsync(p.Id, false);
                    ToastHub.Warn("pedido recusado");
                    await RefreshDevicesOnlyAsync();
                }, "DangerButtonStyle");
                deny.Margin = new Thickness(8, 0, 0, 0);
                acts.Children.Add(approve);
                acts.Children.Add(deny);
                Grid.SetColumn(acts, 1);
                row.Children.Add(acts);
                pendSp.Children.Add(row);
            }
        }
        root.Children.Add(UiFactory.CreateCard(pendSp));

        // 3. Aparelhos Autorizados
        var devs = _devices?.Devices ?? [];
        var devSp = new StackPanel();
        devSp.Children.Add(new TextBlock { Text = $"> aparelhos autorizados ({devs.Count})", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 10) });

        if (devs.Count == 0)
        {
            devSp.Children.Add(new TextBlock { Text = "nenhum celular pareado no momento.", Style = UiFactory.StyleOf("SecondaryTextStyle") });
        }
        else
        {
            foreach (var d in devs)
            {
                var exp = DateTimeOffset.FromUnixTimeMilliseconds(d.ExpiresAt).LocalDateTime;
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var ico = Theme.PixelIcons.Create("mobile", 15, UiFactory.Brush("AccentBrush"));
                var icoBox = new Border
                {
                    Width = 30,
                    Height = 30,
                    Background = UiFactory.Brush("BgBrush"),
                    BorderBrush = UiFactory.Brush("EdgeStrongBrush"),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = ico
                };
                Grid.SetColumn(icoBox, 0);
                row.Children.Add(icoBox);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock
                {
                    Text = d.Name,
                    FontWeight = FontWeights.Bold,
                    FontSize = 13,
                    Foreground = UiFactory.Brush("TextBrush")
                });
                info.Children.Add(new TextBlock
                {
                    Text = $"válido até {exp:dd/MM/yyyy}",
                    Style = UiFactory.StyleOf("SecondaryTextStyle"),
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                Grid.SetColumn(info, 1);
                row.Children.Add(info);

                var revBtn = UiFactory.CreateButton("revogar", () =>
                    _confirm("revogar acesso", $"desconectar '{d.Name}'? seus registros no pc permanecem intactos.", "revogar", async () =>
                    {
                        await _api.RevokeDeviceAsync(d.Id);
                        ToastHub.Warn($"acesso de '{d.Name}' revogado");
                        await RefreshDevicesOnlyAsync();
                    }, true), "DangerButtonStyle");
                revBtn.Padding = new Thickness(10, 5, 10, 5);
                revBtn.VerticalAlignment = VerticalAlignment.Center;
                revBtn.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(revBtn, 2);
                row.Children.Add(revBtn);

                devSp.Children.Add(new Border
                {
                    Background = UiFactory.Brush("BgDeepBrush"),
                    BorderBrush = UiFactory.Brush("EdgeBrush"),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 8),
                    SnapsToDevicePixels = true,
                    Child = row
                });
            }
        }
        root.Children.Add(UiFactory.CreateCard(devSp));

        Content = scroller;
    }
}

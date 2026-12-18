using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using RoutineDesktop.Controls;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class SettingsView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly RoutinePaths _paths;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private readonly Action _onPrefsChanged;
    private readonly Action<string>? _applyTheme;
    private DispatcherTimer? _volSaveTimer;

    public SettingsView(
        RoutineApiClient api,
        RoutinePaths paths,
        Action<UIElement> showModal,
        Action closeModal,
        Action onPrefsChanged,
        Action<string>? applyTheme = null)
    {
        _api = api;
        _paths = paths;
        _showModal = showModal;
        _closeModal = closeModal;
        _onPrefsChanged = onPrefsChanged;
        _applyTheme = applyTheme;
        Unloaded += (_, _) =>
        {
            if (_volSaveTimer is not null && _volSaveTimer.IsEnabled)
            {
                _volSaveTimer.Stop();
                _api.SavePreferences(_api.Preferences);
            }
        };
        Render();
    }

    private void Render()
    {
        var savedScroll = (Content as ScrollViewer)?.VerticalOffset ?? 0;
        var scroller = UiFactory.CreateCenteredPage(out var root);
        if (savedScroll > 0)
            scroller.Loaded += (_, _) => scroller.ScrollToVerticalOffset(savedScroll);
        var prefs = _api.Preferences;
        var profile = _api.State.Profile;

        root.Children.Add(UiFactory.CreatePageHeader(
            "07", "settings", "ajustes",
            "perfil, áudio nativo, aparência 16-bit, backups e diagnóstico"));

        // 1. Perfil
        var profSp = new StackPanel();
        profSp.Children.Add(new TextBlock { Text = "> perfil", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 10) });
        var hMeters = TrainingEngine.NormalizeHeightMeters(profile.Height);
        var hBox = new TextBox { Text = hMeters.ToString("0.00", CultureInfo.InvariantCulture) };
        var wBox = new TextBox { Text = profile.Weight.ToString("0.#", CultureInfo.InvariantCulture) };
        var nBox = new TextBox { Text = profile.Notes };
        profSp.Children.Add(UiFactory.CreateUniformRow(
            UiFactory.CreateLabeledField("altura (m, ex: 1.70 ou 170)", hBox),
            UiFactory.CreateLabeledField("peso (kg)", wBox)));
        profSp.Children.Add(UiFactory.CreateLabeledField("notas pessoais", nBox));
        var saveProf = UiFactory.CreateButton("salvar perfil", async () =>
        {
            var next = _api.CloneState();
            if (double.TryParse(hBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0)
                next.Profile.Height = TrainingEngine.NormalizeHeightMeters(h);
            if (double.TryParse(wBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && w > 0)
                next.Profile.Weight = w;
            next.Profile.Notes = nBox.Text.Trim();
            await _api.SaveStateAsync(next);
            ToastHub.Ok("perfil atualizado");
        }, "PrimaryButtonStyle");
        saveProf.HorizontalAlignment = HorizontalAlignment.Left;
        profSp.Children.Add(saveProf);
        root.Children.Add(UiFactory.CreateCard(profSp));

        // 2. Som e Apito Nativo (com Terminal Fader + leitura ao vivo)
        var soundSp = new StackPanel();
        soundSp.Children.Add(new TextBlock { Text = "> som e apito (pcm nativo)", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 10) });

        var volRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
        var volSlider = new Slider { Minimum = 0, Maximum = 1, Value = prefs.BeepVolume, Width = 260, VerticalAlignment = VerticalAlignment.Center };
        var volReadout = new TextBlock
        {
            Text = $"[ {(int)Math.Round(prefs.BeepVolume * 100)}% ]",
            Foreground = UiFactory.Brush("AccentBrush"),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        if (_volSaveTimer is null)
        {
            _volSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _volSaveTimer.Tick += (_, _) =>
            {
                _volSaveTimer.Stop();
                _api.SavePreferences(_api.Preferences);
            };
        }
        volSlider.ValueChanged += (_, _) =>
        {
            prefs.BeepVolume = volSlider.Value;
            volReadout.Text = $"[ {(int)Math.Round(prefs.BeepVolume * 100)}% ]";
            _volSaveTimer.Stop();
            _volSaveTimer.Start();
        };
        volRow.Children.Add(volSlider);
        volRow.Children.Add(volReadout);
        soundSp.Children.Add(volRow);
        var soundRow = new StackPanel { Orientation = Orientation.Horizontal };
        var testShort = UiFactory.CreateButton("testar 3-2-1", () => TonePlayer.PlayCountdownBeep(prefs.BeepVolume));
        var testDone = UiFactory.CreateButton("testar conclusão", () => TonePlayer.PlayCompleteBeep(prefs.BeepVolume));
        testDone.Margin = new Thickness(8, 0, 0, 0);
        soundRow.Children.Add(testShort);
        soundRow.Children.Add(testDone);
        soundSp.Children.Add(soundRow);
        root.Children.Add(UiFactory.CreateCard(soundSp));

        // 3. Aparência, Galeria de Temas & Acessibilidade
        var uiSp = new StackPanel();
        uiSp.Children.Add(new TextBlock { Text = "> temas da suíte · experimente ao vivo", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 4) });
        uiSp.Children.Add(new TextBlock
        {
            Text = "phosphor é o visual padrão do routine. clique em qualquer paleta abaixo para testar na hora.",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        // Galeria com swatches 3-tons (Bg / Surface / Accent)
        var themeWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        foreach (var t in Theme.SuiteThemes.All)
        {
            var theme = t;
            var isSel = Theme.SuiteThemes.Current.Id == theme.Id;
            var chipContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var swatchStrip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var hex in new[] { theme.BgDeep, theme.Surface2, theme.Accent })
            {
                swatchStrip.Children.Add(new System.Windows.Shapes.Rectangle
                {
                    Width = 7,
                    Height = 11,
                    Fill = new System.Windows.Media.SolidColorBrush(Theme.SuiteThemes.Parse(hex)),
                    Margin = new Thickness(0, 0, 1, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            chipContent.Children.Add(swatchStrip);
            chipContent.Children.Add(new TextBlock
            {
                Text = isSel ? $"{theme.DisplayName} [ativo]" : theme.DisplayName,
                VerticalAlignment = VerticalAlignment.Center
            });

            var btn = new Button
            {
                Content = chipContent,
                Style = UiFactory.StyleOf(isSel ? "PrimaryButtonStyle" : "TerminalButtonStyle"),
                Padding = new Thickness(11, 7, 11, 7),
                Margin = new Thickness(0, 0, 8, 8)
            };
            btn.Click += (_, _) =>
            {
                prefs.ThemeId = theme.Id;
                _api.SavePreferences(prefs);
                if (_applyTheme is not null) _applyTheme(theme.Id);
                else Theme.SuiteThemes.Apply(theme.Id);
                ToastHub.Ok($"tema aplicado: {theme.DisplayName}");
            };
            themeWrap.Children.Add(btn);
        }
        uiSp.Children.Add(themeWrap);

        var ditherCb = new CheckBox { Content = "textura bayer dither 1-bit nas bordas (suíte krono)", IsChecked = prefs.AmbientDither, Margin = new Thickness(0, 0, 0, 8) };
        ditherCb.Click += (_, _) => { prefs.AmbientDither = ditherCb.IsChecked == true; _api.SavePreferences(prefs); _onPrefsChanged(); };
        var reducedCb = new CheckBox { Content = "reduzir movimento (pausa varredura e cascata)", IsChecked = prefs.ReducedMotion, Margin = new Thickness(0, 0, 0, 8) };
        reducedCb.Click += (_, _) => { prefs.ReducedMotion = reducedCb.IsChecked == true; _api.SavePreferences(prefs); _onPrefsChanged(); };
        var prevCb = new CheckBox { Content = "mostrar referência da última sessão durante o treino", IsChecked = prefs.ShowPreviousInTraining, Margin = new Thickness(0, 0, 0, 12) };
        prevCb.Click += (_, _) => { prefs.ShowPreviousInTraining = prevCb.IsChecked == true; _api.SavePreferences(prefs); };
        uiSp.Children.Add(ditherCb);
        uiSp.Children.Add(reducedCb);
        uiSp.Children.Add(prevCb);

        uiSp.Children.Add(new TextBlock { Text = "> comportamento ao clicar em fechar (×)", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 4, 0, 8) });
        var closeRow = new WrapPanel();
        foreach (var (modeKey, modeLabel) in new[] { ("ask", "sempre perguntar"), ("server-only", "apenas servidor na bandeja"), ("exit", "fechar definitivamente") })
        {
            var k = modeKey;
            var isCur = string.Equals(prefs.CloseBehavior, k, StringComparison.OrdinalIgnoreCase);
            var cbBtn = UiFactory.CreateButton(modeLabel, () =>
            {
                prefs.CloseBehavior = k;
                _api.SavePreferences(prefs);
                ToastHub.Ok($"ao fechar: {modeLabel}");
                Render();
            }, isCur ? "PrimaryButtonStyle" : "TerminalButtonStyle");
            cbBtn.Margin = new Thickness(0, 0, 8, 6);
            closeRow.Children.Add(cbBtn);
        }
        uiSp.Children.Add(closeRow);
        root.Children.Add(UiFactory.CreateCard(uiSp));

        // 4. Dados, Backups e Diagnóstico
        var dataSp = new StackPanel();
        dataSp.Children.Add(new TextBlock { Text = "> dados, backups e diagnóstico", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 8) });
        dataSp.Children.Add(new TextBlock
        {
            Text = $"pasta local: {_paths.DataDir}",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        });
        var dataRow = new WrapPanel();
        var expBtn = UiFactory.CreateButton("exportar backup (.json)", () => _ = ExportBackupAsync(), "PrimaryButtonStyle");
        var impBtn = UiFactory.CreateButton("importar / restaurar", () => _ = OpenBackupsModalAsync());
        var openDirBtn = UiFactory.CreateButton("abrir pasta de dados", () => Process.Start(new ProcessStartInfo(_paths.DataDir) { UseShellExecute = true }));
        var diagBtn = UiFactory.CreateButton("diagnóstico", OpenDiagnosticsModal);
        expBtn.Margin = new Thickness(0, 0, 8, 8);
        impBtn.Margin = new Thickness(0, 0, 8, 8);
        openDirBtn.Margin = new Thickness(0, 0, 8, 8);
        diagBtn.Margin = new Thickness(0, 0, 8, 8);
        dataRow.Children.Add(expBtn);
        dataRow.Children.Add(impBtn);
        dataRow.Children.Add(openDirBtn);
        dataRow.Children.Add(diagBtn);
        dataSp.Children.Add(dataRow);
        root.Children.Add(UiFactory.CreateCard(dataSp));

        Content = scroller;
    }

    private async Task ExportBackupAsync()
    {
        var bytes = await _api.ExportBackupAsync();
        if (bytes is null) return;
        var dlg = new SaveFileDialog
        {
            FileName = $"routine-backup-{DateTime.Now:yyyy-MM-dd}.json",
            Filter = "JSON (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            await File.WriteAllBytesAsync(dlg.FileName, bytes);
            ToastHub.Ok("backup exportado com sucesso");
        }
    }

    private async Task OpenBackupsModalAsync()
    {
        var list = await _api.GetBackupsAsync();
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> backups locais e restauração", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });

        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var createBtn = UiFactory.CreateButton("+ criar backup manual", async () =>
        {
            await _api.CreateManualBackupAsync();
            await OpenBackupsModalAsync();
        }, "PrimaryButtonStyle");
        var fromFileBtn = UiFactory.CreateButton("importar arquivo .json", () => _ = ImportFilePreviewAsync());
        fromFileBtn.Margin = new Thickness(8, 0, 0, 0);
        topRow.Children.Add(createBtn);
        topRow.Children.Add(fromFileBtn);
        sp.Children.Add(topRow);

        var scroller = new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var items = new StackPanel();
        foreach (var b in list.Where(x => !x.Invalid).Take(12))
        {
            var sum = b.Summary is not null ? $"{b.Summary.History} treinos · {b.Summary.DiaryDays} diários" : "";
            var createdLabel = DateTimeOffset.TryParse(b.CreatedAt, out var dt)
                ? dt.LocalDateTime.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
                : TrainingEngine.FormatDateBr(b.Id);
            var btn = UiFactory.CreateButton($"[{b.Type}] {createdLabel} — {sum}", () => _ = PreviewAndRestoreAsync(b.Id, null));
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.Margin = new Thickness(0, 0, 0, 6);
            items.Children.Add(btn);
        }
        scroller.Content = items;
        sp.Children.Add(scroller);

        var close = UiFactory.CreateButton("fechar", _closeModal);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 12, 0, 0);
        sp.Children.Add(close);
        _showModal(sp);
    }

    private async Task ImportFilePreviewAsync()
    {
        var dlg = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(dlg.FileName));
            await PreviewAndRestoreAsync(null, doc.RootElement.Clone());
        }
        catch { }
    }

    private async Task PreviewAndRestoreAsync(string? backupId, JsonElement? raw)
    {
        var preview = await _api.PreviewBackupAsync(backupId, raw);
        if (preview is null) return;

        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> confirmar restauração", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });
        sp.Children.Add(new TextBlock
        {
            Text = $"atual: {preview.Current?.History ?? 0} treinos, {preview.Current?.DiaryDays ?? 0} diários\n" +
                   $"backup: {preview.Backup?.History ?? 0} treinos, {preview.Backup?.DiaryDays ?? 0} diários\n\n" +
                   "um backup de segurança do estado atual será criado automaticamente antes de restaurar.",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 14)
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var confirm = UiFactory.CreateButton("restaurar agora", async () =>
        {
            await _api.RestoreBackupAsync(preview.Token, preview.Revision);
            ToastHub.Ok("backup restaurado");
            _closeModal();
        }, "DangerButtonStyle");
        row.Children.Add(cancel);
        row.Children.Add(confirm);
        sp.Children.Add(row);
        _showModal(sp);
    }

    private void OpenDiagnosticsModal()
    {
        var proc = Process.GetCurrentProcess();
        var ramMb = proc.WorkingSet64 / (1024.0 * 1024.0);
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> diagnóstico nativo", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });
        sp.Children.Add(new TextBlock
        {
            Text = $"motor ui: wpf nativo (.net 10 · zero webview2)\n" +
                   $"memória desktop (working set): {ramMb:0.0} MB\n" +
                   $"servidor local: {_api.BaseUrl}\n" +
                   $"revisão atual: {_api.Revision}\n" +
                   $"pasta de dados: {_paths.DataDir}\n" +
                   $"project id: {_paths.ProjectId[..12]}…",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 16)
        });
        var close = UiFactory.CreateButton("fechar", _closeModal);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        sp.Children.Add(close);
        _showModal(sp);
    }
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RoutineDesktop.Models;
using RoutineDesktop.Services;
using RoutineDesktop.Theme;

namespace RoutineDesktop.Controls;

public sealed record StreakTierInfo(
    int Milestone,
    int NextMilestone,
    string BadgeIcon,
    string Title,
    string Subtitle,
    bool IsGoldTier);

/// <summary>
/// Card Relicário de Constância (38% direito da Visão Geral):
/// - Monograma R gótico 16-bit com aura/faíscas pixeladas progressivas ao atingir 5d, 10d, 21d e 30d
/// - Indicador visual da próxima conquista (ou selo desbloqueado)
/// - Progresso do ciclo em blocos segmentados 16-bit
/// - Heatmap pixelado clicável de 28 dias (4 semanas × 7 dias)
/// - Peso/altura e acesso rápido a ajustes.
/// </summary>
public static class ConstancyReliquary
{
    public static StreakTierInfo EvaluateTier(int streak)
    {
        if (streak >= 30) return new(30, 30, "✦", "30d · lendário", "disciplina inquebrável", true);
        if (streak >= 21) return new(21, 30, "★★★", "21d · hábito forjado", "próximo marco: 30d", true);
        if (streak >= 10) return new(10, 21, "★★", "10d · consistência bruta", "próximo marco: 21d", false);
        if (streak >= 5)  return new(5,  10, "★", "5d · ritmo travado", "próximo marco: 10d", false);
        return new(0, 5, "·", "aquecendo", $"faltam {Math.Max(1, 5 - streak)}d para o selo 5d", false);
    }

    public static Border Create(
        RoutineState state,
        CycleData cycle,
        bool reducedMotion,
        Action onEditProfile,
        Action<string, List<HistoryEntry>>? onSelectDay = null,
        Action? onOpenProfile = null)
    {
        var sp = new StackPanel();
        var streakInfo = TrainingEngine.CalculateStreakWithShields(state.History);
        var streak = streakInfo.ActiveStreak;
        var tier = EvaluateTier(streak);
        var unlocked = tier.Milestone >= 5;

        // Cabeçalho com Monograma R (com aura/faíscas 16-bit a partir de 5d!) + Streak
        var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var plaqueHost = new StreakPlaqueControl(tier.Milestone, reducedMotion)
        {
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        head.Children.Add(plaqueHost);

        var cycleSessions = state.History.Count(h => h.CycleId == cycle.Id);
        var pct = cycle.Goal > 0 ? Math.Min(100, (int)Math.Round(cycleSessions * 100.0 / cycle.Goal)) : 0;

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = "> constância",
            Style = UiFactory.StyleOf("EyebrowStyle")
        });
        info.Children.Add(new TextBlock
        {
            Text = $"{streak}d seguidos",
            FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
            FontSize = 36,
            Foreground = unlocked
                ? (tier.IsGoldTier ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush"))
                : (streak > 0 ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("TextBrush"))
        });
        Grid.SetColumn(info, 1);
        head.Children.Add(info);
        sp.Children.Add(head);

        // Faixa de Recompensa / Selo 16-bit (desbloqueado em 5d+) ou medidor de 5 blocos até o primeiro selo
        if (unlocked)
        {
            var badgeBg = tier.IsGoldTier ? UiFactory.Brush("WarnSurfaceBrush") : UiFactory.Brush("AccentSurfaceBrush");
            var badgeEdge = tier.IsGoldTier ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush");
            var badgeRow = new Grid();
            badgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            badgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            badgeRow.Children.Add(new TextBlock
            {
                Text = $"{tier.BadgeIcon} {tier.Title}",
                Foreground = badgeEdge,
                FontWeight = FontWeights.Bold,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            var nextLabel = new TextBlock
            {
                Text = tier.Subtitle,
                Foreground = UiFactory.Brush("SecondaryBrush"),
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nextLabel, 1);
            badgeRow.Children.Add(nextLabel);

            sp.Children.Add(new Border
            {
                Background = badgeBg,
                BorderBrush = badgeEdge,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 0, 0, 12),
                SnapsToDevicePixels = true,
                Child = badgeRow
            });
        }
        else
        {
            var goalRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            goalRow.Children.Add(new TextBlock
            {
                Text = $"selo 5d: {streak}/5",
                Style = UiFactory.StyleOf("EyebrowStyle")
            });
            goalRow.Children.Add(new TextBlock
            {
                Text = tier.Subtitle,
                Style = UiFactory.StyleOf("EyebrowStyle"),
                Foreground = UiFactory.Brush("AccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            sp.Children.Add(goalRow);

            var pipGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            for (var i = 0; i < 5; i++)
            {
                pipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var lit = i < streak;
                var pip = new Border
                {
                    Height = 8,
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                    Background = lit ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("BgDeepBrush"),
                    BorderBrush = lit ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("EdgeStrongBrush"),
                    BorderThickness = new Thickness(1)
                };
                Grid.SetColumn(pip, i);
                pipGrid.Children.Add(pip);
            }
            sp.Children.Add(pipGrid);
        }

        // Progresso do ciclo em blocos segmentados 16-bit (12 blocos)
        var progHead = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        progHead.Children.Add(new TextBlock { Text = $"ciclo: {cycleSessions}/{cycle.Goal}", Style = UiFactory.StyleOf("EyebrowStyle") });
        progHead.Children.Add(new TextBlock { Text = $"{pct}%", Style = UiFactory.StyleOf("EyebrowStyle"), Foreground = UiFactory.Brush("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Right });
        sp.Children.Add(progHead);

        const int segments = 12;
        var filledSegments = (int)Math.Round(segments * (pct / 100.0));
        var segGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        for (var i = 0; i < segments; i++)
        {
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cell = new Border
            {
                Height = 10,
                Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                Background = i < filledSegments ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("BgDeepBrush"),
                BorderBrush = i < filledSegments ? UiFactory.Brush("AccentDimBrush") : UiFactory.Brush("EdgeBrush"),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(cell, i);
            segGrid.Children.Add(cell);
        }
        sp.Children.Add(segGrid);

        // Heatmap pixelado Dom -> Sáb (4 semanas alinhadas)
        var calHead = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        calHead.Children.Add(new TextBlock
        {
            Text = "> calendário (dom–sáb)",
            Style = UiFactory.StyleOf("EyebrowStyle")
        });
        if (streakInfo.AvailableShields > 0)
        {
            calHead.Children.Add(new TextBlock
            {
                Text = $"◈ escudos: {streakInfo.AvailableShields}/2",
                Style = UiFactory.StyleOf("EyebrowStyle"),
                Foreground = UiFactory.Brush("WarnBrush"),
                HorizontalAlignment = HorizontalAlignment.Right,
                ToolTip = "Escudo de constância ganho a cada 5d seguidos (protege faltas automaticamente)"
            });
        }
        sp.Children.Add(calHead);

        var trainedByDate = state.History
            .GroupBy(h => h.Date)
            .ToDictionary(g => g.Key, g => g.ToList());

        var today = DateOnly.FromDateTime(DateTime.Now);
        var weekEnd = today.AddDays(6 - (int)today.DayOfWeek);
        var startDay = weekEnd.AddDays(-27);

        var dowRow = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        var dows = new[] { "D", "S", "T", "Q", "Q", "S", "S" };
        for (var c = 0; c < 7; c++)
        {
            dowRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lbl = new TextBlock
            {
                Text = dows[c],
                Style = UiFactory.StyleOf("EyebrowStyle"),
                FontSize = 9.5,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(lbl, c);
            dowRow.Children.Add(lbl);
        }
        sp.Children.Add(dowRow);

        var heatGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        for (var c = 0; c < 7; c++) heatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < 4; r++) heatGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });

        for (var i = 0; i < 28; i++)
        {
            var day = startDay.AddDays(i);
            var key = day.ToString("yyyy-MM-dd");
            var isFuture = day > today;
            var hasWorkout = false;
            List<HistoryEntry>? entries = null;
            if (!isFuture && trainedByDate.TryGetValue(key, out entries) && entries.Count > 0)
                hasWorkout = true;
            var isProtected = !isFuture && !hasWorkout && streakInfo.ProtectedDates.Contains(key);
            var isToday = day == today;

            var bg = isFuture
                ? Brushes.Transparent
                : hasWorkout
                    ? UiFactory.Brush("AccentBrush")
                    : isProtected
                        ? UiFactory.Brush("WarnSurfaceBrush")
                        : UiFactory.Brush("BgDeepBrush");
            var baseBorder = isToday
                ? UiFactory.Brush("TextBrush")
                : hasWorkout
                    ? UiFactory.Brush("AccentDimBrush")
                    : isProtected
                        ? UiFactory.Brush("WarnBrush")
                        : UiFactory.Brush("EdgeBrush");

            var cell = new Border
            {
                Margin = new Thickness(2),
                Background = bg,
                BorderBrush = baseBorder,
                BorderThickness = new Thickness(1),
                Opacity = isFuture ? 0.35 : 1.0,
                Cursor = hasWorkout ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow,
                ToolTip = isFuture
                    ? $"{day:dd/MM/yyyy}: por vir"
                    : hasWorkout
                        ? $"{day:dd/MM/yyyy}: {string.Join(", ", entries!.Select(e => e.WorkoutName))} (clique p/ resumo)"
                        : isProtected
                            ? $"{day:dd/MM/yyyy}: protegido por escudo de constância"
                            : $"{day:dd/MM/yyyy}: sem treino"
            };
            if (hasWorkout && onSelectDay is not null)
            {
                var capturedKey = key;
                var capturedEntries = entries!;
                cell.MouseEnter += (_, _) => cell.BorderBrush = UiFactory.Brush("TextBrush");
                cell.MouseLeave += (_, _) => cell.BorderBrush = baseBorder;
                cell.MouseLeftButtonUp += (_, _) => onSelectDay(capturedKey, capturedEntries);
            }
            Grid.SetRow(cell, i / 7);
            Grid.SetColumn(cell, i % 7);
            heatGrid.Children.Add(cell);
        }
        sp.Children.Add(heatGrid);

        // Rodapé do Relicário: peso atual + altura normalizada em m + botões
        var foot = new Grid();
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.Children.Add(new TextBlock
        {
            Text = $"peso: {state.Profile.Weight:0.#} kg · {TrainingEngine.FormatHeightBr(state.Profile.Height)}",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var footBtns = new StackPanel { Orientation = Orientation.Horizontal };
        if (onOpenProfile is not null)
        {
            var badgesBtn = UiFactory.CreateButton("selos", onOpenProfile);
            badgesBtn.Padding = new Thickness(8, 3, 8, 3);
            badgesBtn.Margin = new Thickness(0, 0, 6, 0);
            footBtns.Children.Add(badgesBtn);
        }
        var editBtn = UiFactory.CreateButton("editar", onEditProfile);
        editBtn.Padding = new Thickness(8, 3, 8, 3);
        footBtns.Children.Add(editBtn);
        Grid.SetColumn(footBtns, 1);
        foot.Children.Add(footBtns);
        sp.Children.Add(foot);

        var cardBorder = unlocked
            ? (tier.IsGoldTier ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentDimBrush"))
            : UiFactory.Brush("EdgeBrush");
        return UiFactory.CreateCard(sp, margin: new Thickness(0), borderBrush: cardBorder, tacticalCorners: true);
    }

    private static readonly BitmapImage RoutineLogo = CreateFrozenLogo();

    private static BitmapImage CreateFrozenLogo()
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri("pack://application:,,,/Assets/routine.png");
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    /// <summary>
    /// Placa 16-bit do Monograma R: a partir de 5d ganha aura luminosa e faíscas pixeladas orbitando a moldura.
    /// </summary>
    private sealed class StreakPlaqueControl : Grid
    {
        public StreakPlaqueControl(int milestone, bool reducedMotion)
        {
            var unlocked = milestone >= 5;
            Width = unlocked ? 64 : 54;
            Height = unlocked ? 64 : 54;
            SnapsToDevicePixels = true;

            if (unlocked)
            {
                Children.Add(new PixelAuraElement(milestone, reducedMotion));
            }

            var edgeCol = SuiteThemes.Parse(SuiteThemes.Current.EdgeStrong);
            var glowCol = SuiteThemes.Parse(milestone >= 21 ? SuiteThemes.Current.Warn : SuiteThemes.Current.Accent);
            var plaqueBrush = new SolidColorBrush(unlocked ? glowCol : edgeCol);

            var img = new Image
            {
                Source = RoutineLogo,
                Width = 36,
                Height = 36
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);

            var plaque = new Border
            {
                Width = 52,
                Height = 52,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = UiFactory.Brush("BgDeepBrush"),
                BorderBrush = plaqueBrush,
                BorderThickness = new Thickness(unlocked ? 1.5 : 1),
                Child = img
            };

            if (!reducedMotion)
            {
                var pulse = new ColorAnimation(
                    unlocked ? SuiteThemes.Parse(SuiteThemes.Current.AccentDim) : edgeCol,
                    glowCol,
                    TimeSpan.FromSeconds(unlocked ? 1.4 : 2.6))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                plaqueBrush.BeginAnimation(SolidColorBrush.ColorProperty, pulse);
            }

            Children.Add(plaque);
        }
    }

    private sealed class PixelAuraElement : FrameworkElement
    {
        private readonly int _milestone;
        private readonly bool _reducedMotion;
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private SolidColorBrush? _primaryBrush;
        private SolidColorBrush? _brightBrush;
        private string? _cachedThemeId;

        public PixelAuraElement(int milestone, bool reducedMotion)
        {
            _milestone = milestone;
            _reducedMotion = reducedMotion;
            SnapsToDevicePixels = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

            _timer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(90)
            };
            _timer.Tick += (_, _) => InvalidateVisual();

            Loaded += (_, _) => { if (!_reducedMotion && IsVisible) _timer.Start(); };
            Unloaded += (_, _) => _timer.Stop();
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible && !_reducedMotion && IsLoaded) _timer.Start();
                else _timer.Stop();
            };
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            var p = SuiteThemes.Current;
            if (_cachedThemeId != p.Id || _primaryBrush is null || _brightBrush is null)
            {
                _primaryBrush = new SolidColorBrush(SuiteThemes.Parse(_milestone >= 21 ? p.Warn : p.Accent));
                _brightBrush = new SolidColorBrush(SuiteThemes.Parse(p.FieldCrest));
                _primaryBrush.Freeze();
                _brightBrush.Freeze();
                _cachedThemeId = p.Id;
            }
            var primary = _primaryBrush;
            var bright = _brightBrush;

            // 4 cantos pixelados externos + faíscas orbitando o perímetro 52×52
            dc.DrawRectangle(primary, null, new Rect(0, 0, 3, 3));
            dc.DrawRectangle(primary, null, new Rect(w - 3, 0, 3, 3));
            dc.DrawRectangle(primary, null, new Rect(0, h - 3, 3, 3));
            dc.DrawRectangle(primary, null, new Rect(w - 3, h - 3, 3, 3));

            var sparkCount = _milestone >= 21 ? 6 : (_milestone >= 10 ? 4 : 3);
            var t = _reducedMotion ? 0.5 : _clock.Elapsed.TotalSeconds * 1.45;
            var perim = (w - 3) * 2 + (h - 3) * 2;

            for (var i = 0; i < sparkCount; i++)
            {
                var pos = ((t * 28.0) + (i * perim / sparkCount)) % perim;
                double sx, sy;
                if (pos < w - 3) { sx = pos; sy = 0; }
                else if (pos < (w - 3) + (h - 3)) { sx = w - 3; sy = pos - (w - 3); }
                else if (pos < 2 * (w - 3) + (h - 3)) { sx = (w - 3) - (pos - (w - 3) - (h - 3)); sy = h - 3; }
                else { sx = 0; sy = (h - 3) - (pos - 2 * (w - 3) - (h - 3)); }

                dc.DrawRectangle(i % 2 == 0 ? bright : primary, null, new Rect(Math.Round(sx), Math.Round(sy), 3, 3));
            }
        }
    }
}

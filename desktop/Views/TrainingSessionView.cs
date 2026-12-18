using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

/// <summary>
/// Player nativo de treino com:
/// - Configuração pré-treino (manual/auto para tempo, transição, descanso de circuito)
/// - Confirmação manual obrigatória para exercícios por repetições
/// - Cronômetro monotônico baseado em Stopwatch.GetTimestamp() (imune a drift/hibernação)
/// - Apito nativo PCM 16-bit (3-2-1 + conclusão), undo, edição mid-session e revisão final.
/// </summary>
public sealed class TrainingSessionView : UserControl
{
    private enum Phase { Setup, Ready, RunningTime, Rest, Review }

    private readonly RoutineApiClient _api;
    private readonly WorkoutData _workout;
    private readonly Action _onFinish;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;

    private readonly DispatcherTimer _tickTimer;
    private readonly long _sessionStartedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private readonly Stopwatch _sessionClock = Stopwatch.StartNew();

    private List<TrainingStep> _steps = [];
    private readonly List<SetResult> _results = [];
    private int _stepIndex;
    private Phase _phase = Phase.Setup;

    // Configuração da sessão
    private string _mode;
    private int _transitionSec;
    private string _circuitRest;

    // Cronômetro monotônico (ticks de Stopwatch)
    private bool _timerPaused;
    private double _remainingSec;
    private double _totalTimerSec = 1;
    private long _lastTickTimestamp;
    private int _lastBeepSecond = -1;

    private TextBlock? _clockText;
    private Border? _activeFocusCard;
    private readonly List<Border> _timerSegments = [];
    private TextBox? _repsInput;
    private TextBox? _notesInput;

    private int _lastPaintedSec = -1;
    private int _lastPaintedLit = -1;

    public TrainingSessionView(
        RoutineApiClient api,
        WorkoutData workout,
        Action onFinish,
        Action<UIElement> showModal,
        Action closeModal)
    {
        _api = api;
        _workout = workout;
        _onFinish = onFinish;
        _showModal = showModal;
        _closeModal = closeModal;

        _mode = api.Preferences.DefaultTrainingMode;
        _transitionSec = api.Preferences.DefaultTransitionSeconds;
        _circuitRest = api.Preferences.DefaultCircuitRest;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _tickTimer.Tick += OnTimerTick;
        Unloaded += (_, _) => _tickTimer.Stop();
        Focusable = true;
        PreviewKeyDown += OnSessionKeyDown;

        Render();
    }

    private void OnSessionKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_phase is Phase.Setup or Phase.Review) return;
        if (e.OriginalSource is TextBox && e.Key != System.Windows.Input.Key.Enter) return;

        var step = _steps[_stepIndex];
        if (e.Key == System.Windows.Input.Key.Space)
        {
            e.Handled = true;
            if (_phase is Phase.RunningTime or Phase.Rest)
            {
                _timerPaused = !_timerPaused;
                if (!_timerPaused) _lastTickTimestamp = Stopwatch.GetTimestamp();
                Render();
            }
            else if (_phase == Phase.Ready && step.Exercise.Type == "time")
            {
                StartCountdown(TrainingEngine.ParseDefaultActual(step.Exercise), Phase.RunningTime);
            }
        }
        else if (e.Key == System.Windows.Input.Key.Enter && _phase == Phase.Ready && step.Exercise.Type != "time")
        {
            e.Handled = true;
            var val = int.TryParse(_repsInput?.Text.Trim(), out var n) ? n : TrainingEngine.ParseDefaultActual(step.Exercise);
            RecordStep(step, val);
        }
        else if (_phase == Phase.Rest && e.Key == System.Windows.Input.Key.Left)
        {
            e.Handled = true;
            _remainingSec = Math.Max(0, _remainingSec - 15);
            UpdateTimerVisuals();
        }
        else if (_phase == Phase.Rest && e.Key == System.Windows.Input.Key.Right)
        {
            e.Handled = true;
            _remainingSec += 15;
            _totalTimerSec = Math.Max(_totalTimerSec, _remainingSec);
            UpdateTimerVisuals();
        }
    }

    public string WorkoutName => _workout.Name;
    public double ProgressFraction => _steps.Count > 0 ? Math.Clamp(_results.Count / (double)_steps.Count, 0, 1) : 0;
    public string ProgressSummary => _steps.Count > 0
        ? $"série {_results.Count}/{_steps.Count} pausada"
        : "treino pausado";

    public void PauseForNavigation()
    {
        _timerPaused = true;
        _tickTimer.Stop();
        _sessionClock.Stop();
    }

    public void ResumeFromNavigation()
    {
        _sessionClock.Start();
        if (_phase is Phase.RunningTime or Phase.Rest)
        {
            _timerPaused = true; // retorna pausado para o usuário retomar com calma
            Render();
        }
    }

    private void StartSession()
    {
        _api.Preferences.DefaultTrainingMode = _mode;
        _api.Preferences.DefaultTransitionSeconds = _transitionSec;
        _api.Preferences.DefaultCircuitRest = _circuitRest;
        _api.SavePreferences(_api.Preferences);

        _steps = TrainingEngine.BuildSteps(_workout, _circuitRest);
        _stepIndex = 0;
        _results.Clear();
        EnterCurrentStep();
    }

    private void EnterCurrentStep()
    {
        _tickTimer.Stop();
        if (_stepIndex >= _steps.Count)
        {
            _phase = Phase.Review;
            Render();
            return;
        }

        var step = _steps[_stepIndex];
        if (step.Exercise.Type == "time" && _mode == "auto")
        {
            StartCountdown(TrainingEngine.ParseDefaultActual(step.Exercise), Phase.RunningTime);
        }
        else
        {
            _phase = Phase.Ready;
            Render();
        }
    }

    private void StartCountdown(int seconds, Phase phase)
    {
        _phase = phase;
        _remainingSec = Math.Max(0, seconds);
        _totalTimerSec = Math.Max(1, _remainingSec);
        _timerPaused = false;
        _lastTickTimestamp = Stopwatch.GetTimestamp();
        _lastBeepSecond = -1;
        _tickTimer.Start();
        Render();
    }

    private void UpdateTimerVisuals()
    {
        var ceilSec = (int)Math.Ceiling(_remainingSec);
        var ratio = Math.Clamp(_remainingSec / Math.Max(1, _totalTimerSec), 0, 1);
        var lit = _timerSegments.Count > 0 ? (int)Math.Ceiling(ratio * _timerSegments.Count) : 0;

        if (ceilSec != _lastPaintedSec)
        {
            _lastPaintedSec = ceilSec;
            if (_clockText is not null)
            {
                _clockText.Text = TrainingEngine.FormatSeconds(ceilSec);
                if (ceilSec is 3 or 2 or 1)
                    _clockText.Foreground = UiFactory.Brush("WarnBrush");
                else
                    _clockText.Foreground = _phase == Phase.Rest ? UiFactory.Brush("TextBrush") : UiFactory.Brush("AccentBrush");

                if (!_timerPaused && !_api.Preferences.ReducedMotion)
                {
                    if (_clockText.RenderTransform is not System.Windows.Media.ScaleTransform st)
                    {
                        st = new System.Windows.Media.ScaleTransform(1, 1);
                        _clockText.RenderTransformOrigin = new Point(0.5, 0.5);
                        _clockText.RenderTransform = st;
                    }
                    var peak = ceilSec is 3 or 2 or 1 ? 1.07 : 1.04;
                    var pulse = new System.Windows.Media.Animation.DoubleAnimation(peak, 1.0, TimeSpan.FromMilliseconds(140))
                    {
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    st.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, pulse);
                    st.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, pulse.Clone());
                }
            }
            if (_activeFocusCard is not null)
            {
                if (ceilSec is 3 or 2 or 1)
                    _activeFocusCard.BorderBrush = UiFactory.Brush("WarnBrush");
                else if (ceilSec is 5 or 4)
                    _activeFocusCard.BorderBrush = UiFactory.Brush("AccentBrush");
                else
                    _activeFocusCard.BorderBrush = UiFactory.Brush("EdgeStrongBrush");
            }
        }

        if (_timerSegments.Count > 0 && (lit != _lastPaintedLit || ceilSec <= 3))
        {
            _lastPaintedLit = lit;
            var fillBrush = ceilSec is 3 or 2 or 1 ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush");
            for (var i = 0; i < _timerSegments.Count; i++)
                _timerSegments[i].Background = i < lit ? fillBrush : UiFactory.Brush("BgBrush");
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_timerPaused) return;
        var now = Stopwatch.GetTimestamp();
        var elapsed = (now - _lastTickTimestamp) / (double)Stopwatch.Frequency;
        _lastTickTimestamp = now;
        _remainingSec = Math.Max(0, _remainingSec - elapsed);

        var ceilSec = (int)Math.Ceiling(_remainingSec);
        UpdateTimerVisuals();

        if (ceilSec is 3 or 2 or 1 && ceilSec != _lastBeepSecond)
        {
            _lastBeepSecond = ceilSec;
            TonePlayer.PlayCountdownBeep(_api.Preferences.BeepVolume);
        }

        if (_remainingSec <= 0.02)
        {
            _tickTimer.Stop();
            TonePlayer.PlayCompleteBeep(_api.Preferences.BeepVolume);
            if (_phase == Phase.RunningTime)
            {
                var step = _steps[_stepIndex];
                RecordStep(step, TrainingEngine.ParseDefaultActual(step.Exercise));
            }
            else if (_phase == Phase.Rest)
            {
                _stepIndex++;
                EnterCurrentStep();
            }
        }
    }

    private void RecordStep(TrainingStep step, int actual)
    {
        _tickTimer.Stop();
        _results.Add(new SetResult
        {
            Id = step.Exercise.Id,
            Name = step.Exercise.Name,
            Block = step.Exercise.Block,
            Type = step.Exercise.Type,
            Target = step.Exercise.Target,
            Sets = step.Exercise.Sets,
            Rest = step.Exercise.Rest,
            Series = step.Series,
            Actual = Math.Clamp(actual, 0, 100000)
        });

        if (step.RestAfterSeconds > 0 && _stepIndex + 1 < _steps.Count)
        {
            StartCountdown(step.RestAfterSeconds, Phase.Rest);
        }
        else
        {
            _stepIndex++;
            EnterCurrentStep();
        }
    }

    private void UndoLastSet()
    {
        if (_results.Count == 0) return;
        _tickTimer.Stop();
        _results.RemoveAt(_results.Count - 1);
        _stepIndex = Math.Max(0, _results.Count);
        _phase = Phase.Ready;
        Render();
    }

    private void Render()
    {
        var scroller = UiFactory.CreateCenteredPage(out var root, maxWidth: 760);

        var headerAction = UiFactory.CreateButton("encerrar", () =>
        {
            _tickTimer.Stop();
            _onFinish();
        }, "DangerButtonStyle");

        root.Children.Add(UiFactory.CreatePageHeader(
            "00", "flame", _workout.Name,
            _phase == Phase.Setup
                ? "configure o ritmo antes de iniciar"
                : $"série {Math.Min(_stepIndex + 1, Math.Max(1, _steps.Count))} de {_steps.Count} · tempo total {TrainingEngine.FormatSeconds((int)_sessionClock.Elapsed.TotalSeconds)}",
            headerAction));

        switch (_phase)
        {
            case Phase.Setup:
                RenderSetup(root);
                break;
            case Phase.Ready:
            case Phase.RunningTime:
            case Phase.Rest:
                RenderActiveStep(root);
                break;
            case Phase.Review:
                RenderReview(root);
                break;
        }

        Content = scroller;
    }

    private void RenderSetup(StackPanel root)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = "> configuração pré-treino",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });
        sp.Children.Add(new TextBlock
        {
            Text = "exercícios por repetições sempre aguardam confirmação manual. exercícios por tempo podem avançar automaticamente.",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 18)
        });

        var modeCombo = new ComboBox { ItemsSource = new[] { "manual", "auto" }, SelectedItem = _mode };
        modeCombo.SelectionChanged += (_, _) => _mode = modeCombo.SelectedItem?.ToString() ?? "manual";

        var restCombo = new ComboBox { ItemsSource = new[] { "round", "exercise" }, SelectedItem = _circuitRest };
        restCombo.SelectionChanged += (_, _) => _circuitRest = restCombo.SelectedItem?.ToString() ?? "round";

        var transBox = new TextBox { Text = _transitionSec.ToString() };
        transBox.TextChanged += (_, _) =>
        {
            if (int.TryParse(transBox.Text, out var t)) _transitionSec = Math.Clamp(t, 0, 30);
        };

        sp.Children.Add(UiFactory.CreateUniformRow(
            UiFactory.CreateLabeledField("modo (exercícios por tempo)", modeCombo),
            UiFactory.CreateLabeledField("descanso em circuito", restCombo),
            UiFactory.CreateLabeledField("transição (seg)", transBox)));

        var startBtn = UiFactory.CreateButton("▶  iniciar treino", StartSession, "PrimaryButtonStyle");
        startBtn.HorizontalAlignment = HorizontalAlignment.Center;
        startBtn.Padding = new Thickness(28, 11, 28, 11);
        startBtn.Margin = new Thickness(0, 14, 0, 0);
        sp.Children.Add(startBtn);

        root.Children.Add(UiFactory.CreateCard(sp, borderBrush: UiFactory.Brush("EdgeStrongBrush")));

        // Lista prévia dos exercícios
        var seq = new StackPanel();
        seq.Children.Add(new TextBlock { Text = "> sequência prevista", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 10) });
        foreach (var ex in _workout.Exercises)
        {
            seq.Children.Add(new TextBlock
            {
                Text = $"[{ex.Block.ToLowerInvariant()}]  {ex.Name}  —  {ex.Sets}× {ex.Target}{(ex.Type == "time" ? "s" : " reps")}  (descanso {ex.Rest}s)",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                Margin = new Thickness(0, 0, 0, 5)
            });
        }
        root.Children.Add(UiFactory.CreateCard(seq));
    }

    private void RenderActiveStep(StackPanel root)
    {
        var step = _steps[_stepIndex];
        var isRest = _phase == Phase.Rest;

        // Barra de progresso do treino
        var pct = _steps.Count > 0 ? (_results.Count * 100.0 / _steps.Count) : 0;
        var barTrack = new Border
        {
            Height = 6,
            Background = UiFactory.Brush("SurfaceBrush"),
            BorderBrush = UiFactory.Brush("EdgeBrush"),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 16)
        };
        var barFill = new Border { Background = UiFactory.Brush("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Left };
        barTrack.Child = barFill;
        barTrack.SizeChanged += (_, e) => barFill.Width = Math.Max(0, (e.NewSize.Width - 2) * (pct / 100.0));
        root.Children.Add(barTrack);

        // Card Central do Foco
        var cardSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        var badge = isRest
            ? UiFactory.CreateBadge("descanso", "TextBrush", "BgBrush", "EdgeStrongBrush")
            : UiFactory.CreateBadge($"{step.Exercise.Block} · série {step.Series}/{step.TotalSeries}", "AccentBrush", "AccentSurfaceBrush", "AccentDimBrush");
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        badge.Margin = new Thickness(0, 0, 0, 14);
        cardSp.Children.Add(badge);

        var title = isRest
            ? (_stepIndex + 1 < _steps.Count ? $"a seguir: {_steps[_stepIndex + 1].Exercise.Name}" : "descanso final")
            : step.Exercise.Name;

        cardSp.Children.Add(new TextBlock
        {
            Text = title.ToLowerInvariant(),
            FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("DisplayFont"),
            FontSize = 38,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });

        if (isRest || _phase == Phase.RunningTime)
        {
            _clockText = new TextBlock
            {
                Text = TrainingEngine.FormatSeconds((int)Math.Ceiling(_remainingSec)),
                FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("DisplayFont"),
                FontSize = 72,
                Foreground = isRest ? UiFactory.Brush("TextBrush") : UiFactory.Brush("AccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 10)
            };
            cardSp.Children.Add(_clockText);

            // Barra segmentada 16-bit do cronômetro (16 blocos)
            _timerSegments.Clear();
            var segRow = new Grid { Width = 320, Margin = new Thickness(0, 0, 0, 16) };
            for (var i = 0; i < 16; i++)
            {
                segRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var seg = new Border
                {
                    Height = 7,
                    Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0),
                    Background = UiFactory.Brush("AccentBrush"),
                    BorderBrush = UiFactory.Brush("EdgeBrush"),
                    BorderThickness = new Thickness(1)
                };
                Grid.SetColumn(seg, i);
                segRow.Children.Add(seg);
                _timerSegments.Add(seg);
            }
            cardSp.Children.Add(segRow);
            UpdateTimerVisuals();

            var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var pauseBtn = UiFactory.CreateButton(_timerPaused ? "▶ retomar" : "⏸ pausar", () =>
            {
                _timerPaused = !_timerPaused;
                if (!_timerPaused) _lastTickTimestamp = Stopwatch.GetTimestamp();
                Render();
            });
            controls.Children.Add(pauseBtn);

            if (isRest)
            {
                var minus = UiFactory.CreateButton("-15s", () => { _remainingSec = Math.Max(0, _remainingSec - 15); Render(); });
                var plus = UiFactory.CreateButton("+15s", () => { _remainingSec += 15; _totalTimerSec = Math.Max(_totalTimerSec, _remainingSec); Render(); });
                var plus30 = UiFactory.CreateButton("+30s", () => { _remainingSec += 30; _totalTimerSec = Math.Max(_totalTimerSec, _remainingSec); Render(); });
                var skip = UiFactory.CreateButton("pular descanso →", () =>
                {
                    _tickTimer.Stop();
                    _stepIndex++;
                    EnterCurrentStep();
                }, "PrimaryButtonStyle");
                minus.Margin = new Thickness(8, 0, 0, 0);
                plus.Margin = new Thickness(8, 0, 0, 0);
                plus30.Margin = new Thickness(8, 0, 0, 0);
                skip.Margin = new Thickness(8, 0, 0, 0);
                controls.Children.Add(minus);
                controls.Children.Add(plus);
                controls.Children.Add(plus30);
                controls.Children.Add(skip);
            }
            else
            {
                var doneNow = UiFactory.CreateButton("concluir agora ✓", () =>
                {
                    var doneSec = Math.Max(1, TrainingEngine.ParseDefaultActual(step.Exercise) - (int)Math.Floor(_remainingSec));
                    RecordStep(step, doneSec);
                }, "PrimaryButtonStyle");
                doneNow.Margin = new Thickness(8, 0, 0, 0);
                controls.Children.Add(doneNow);
            }

            cardSp.Children.Add(controls);
        }
        else
        {
            // Phase.Ready: repetições (confirmação manual) ou tempo (botão iniciar cronômetro)
            cardSp.Children.Add(new TextBlock
            {
                Text = $"meta: {step.Exercise.Target}{(step.Exercise.Type == "time" ? " segundos" : " repetições")}",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            });

            if (step.Exercise.Type == "time")
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                var startTimer = UiFactory.CreateButton($"▶ iniciar cronômetro ({step.Exercise.Target}s)", () =>
                    StartCountdown(TrainingEngine.ParseDefaultActual(step.Exercise), Phase.RunningTime), "PrimaryButtonStyle");
                var markDone = UiFactory.CreateButton("concluir manual ✓", () =>
                    RecordStep(step, TrainingEngine.ParseDefaultActual(step.Exercise)));
                markDone.Margin = new Thickness(10, 0, 0, 0);
                row.Children.Add(startTimer);
                row.Children.Add(markDone);
                cardSp.Children.Add(row);
            }
            else
            {
                var stepper = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 16)
                };
                _repsInput = new TextBox
                {
                    Text = TrainingEngine.ParseDefaultActual(step.Exercise).ToString(),
                    Width = 112,
                    FontSize = 22,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(8, 0, 8, 0)
                };
                var minusOne = UiFactory.CreateButton("-1", () =>
                {
                    var cur = int.TryParse(_repsInput.Text.Trim(), out var n) ? n : 0;
                    _repsInput.Text = Math.Max(0, cur - 1).ToString();
                });
                var plusOne = UiFactory.CreateButton("+1", () =>
                {
                    var cur = int.TryParse(_repsInput.Text.Trim(), out var n) ? n : 0;
                    _repsInput.Text = Math.Min(100000, cur + 1).ToString();
                });
                minusOne.Width = 48;
                plusOne.Width = 48;
                stepper.Children.Add(minusOne);
                stepper.Children.Add(_repsInput);
                stepper.Children.Add(plusOne);
                cardSp.Children.Add(stepper);

                var confirmBtn = UiFactory.CreateButton("✓  concluir série", () =>
                {
                    var val = int.TryParse(_repsInput.Text.Trim(), out var n) ? n : TrainingEngine.ParseDefaultActual(step.Exercise);
                    RecordStep(step, val);
                }, "PrimaryButtonStyle");
                confirmBtn.HorizontalAlignment = HorizontalAlignment.Center;
                confirmBtn.Padding = new Thickness(24, 10, 24, 10);
                cardSp.Children.Add(confirmBtn);
            }
        }

        // Legenda de atalhos de teclado
        cardSp.Children.Add(new TextBlock
        {
            Text = isRest
                ? "[espaço] pausar  ·  [← / →] ±15s"
                : (_phase == Phase.RunningTime ? "[espaço] pausar / retomar" : (step.Exercise.Type == "time" ? "[espaço] iniciar cronômetro" : "[enter] concluir série")),
            Style = UiFactory.StyleOf("EyebrowStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0)
        });

        _activeFocusCard = UiFactory.CreateCard(cardSp, borderBrush: UiFactory.Brush("EdgeStrongBrush"), tacticalCorners: true);
        root.Children.Add(_activeFocusCard);
        if (_results.Count > 0) MotionKit.FlashAccent(_activeFocusCard, _api.Preferences.ReducedMotion);

        // Barra inferior de utilidades (Desfazer + Editar concluídas)
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (_results.Count > 0)
        {
            var undo = UiFactory.CreateButton("← desfazer última série", UndoLastSet);
            var edit = UiFactory.CreateButton($"editar concluídas ({_results.Count})", OpenEditResultsModal);
            edit.Margin = new Thickness(10, 0, 0, 0);
            tools.Children.Add(undo);
            tools.Children.Add(edit);
        }
        root.Children.Add(tools);
    }

    private void RenderReview(StackPanel root)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = "> treino concluído — revisão final",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = UiFactory.Brush("AccentBrush"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        sp.Children.Add(UiFactory.CreateUniformRow(
            UiFactory.CreateStatCell("séries registradas", _results.Count.ToString(), valueColorKey: "AccentBrush"),
            UiFactory.CreateStatCell("duração total", TrainingEngine.FormatSeconds((int)_sessionClock.Elapsed.TotalSeconds))));

        var list = new StackPanel { Margin = new Thickness(0, 16, 0, 14) };
        foreach (var grp in _results.GroupBy(r => r.Name))
        {
            var vals = string.Join(" · ", grp.Select(r => $"{r.Actual}{(r.Type == "time" ? "s" : "")}"));
            list.Children.Add(new TextBlock
            {
                Text = $"• {grp.Key}: {vals}",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                Margin = new Thickness(0, 0, 0, 4)
            });
        }
        sp.Children.Add(list);

        _notesInput = new TextBox
        {
            AcceptsReturn = true,
            Height = 76,
            VerticalContentAlignment = VerticalAlignment.Top,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        sp.Children.Add(UiFactory.CreateLabeledField("observações da sessão (opcional)", _notesInput));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        var editBtn = UiFactory.CreateButton("editar séries", OpenEditResultsModal);
        var saveBtn = UiFactory.CreateButton("✓  finalizar e salvar treino", async () =>
        {
            var next = _api.CloneState();
            var cycle = next.Cycles.First(c => c.Id == next.CurrentCycle);
            next.History.Add(new HistoryEntry
            {
                Id = $"h-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                CycleId = cycle.Id,
                CycleName = cycle.Name,
                Date = DateTime.Now.ToString("yyyy-MM-dd"),
                Started = _sessionStartedMs,
                Duration = Math.Max(1, (int)_sessionClock.Elapsed.TotalSeconds),
                Notes = _notesInput.Text.Trim(),
                Workout = _workout,
                Results = _results.ToList()
            });
            await _api.SaveStateAsync(next);
            ToastHub.Ok("treino registrado no histórico");
            _onFinish();
        }, "PrimaryButtonStyle");
        saveBtn.Margin = new Thickness(10, 0, 0, 0);
        actions.Children.Add(editBtn);
        actions.Children.Add(saveBtn);
        sp.Children.Add(actions);

        root.Children.Add(UiFactory.CreateCard(sp, borderBrush: UiFactory.Brush("AccentDimBrush")));
    }

    private void OpenEditResultsModal()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = "> editar séries concluídas",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        var scroller = new ScrollViewer { MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var list = new StackPanel();
        var boxes = new List<(SetResult Res, TextBox Box)>();

        foreach (var r in _results)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            row.Children.Add(new TextBlock
            {
                Text = $"{r.Name} (série {r.Series})",
                VerticalAlignment = VerticalAlignment.Center
            });
            var tb = new TextBox { Text = r.Actual.ToString(), HorizontalContentAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(tb, 1);
            row.Children.Add(tb);
            boxes.Add((r, tb));
            list.Children.Add(row);
        }
        scroller.Content = list;
        sp.Children.Add(scroller);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var apply = UiFactory.CreateButton("aplicar", () =>
        {
            foreach (var (res, box) in boxes)
            {
                if (int.TryParse(box.Text.Trim(), out var v)) res.Actual = Math.Clamp(v, 0, 100000);
            }
            _closeModal();
            Render();
        }, "PrimaryButtonStyle");
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        sp.Children.Add(actions);

        _showModal(sp);
    }
}

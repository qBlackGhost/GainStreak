using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using System.Linq;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using Avalonia.VisualTree;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

public partial class CaloriesView : UserControl
{
    /// <summary>Below this content width the goal column goes under today's card.</summary>
    private const double TwoColumnMinWidth = 880;

    /// <summary>Lifts the target band to its lower edge (pixels from the chart's bottom).</summary>
    public static readonly IValueConverter BottomMargin =
        new FuncValueConverter<double, Thickness>(bottom => new Thickness(0, 0, 0, bottom));

    public CaloriesView()
    {
        InitializeComponent();
        Columns.SizeChanged += (_, e) => Columns.Classes.Set("stack", e.NewSize.Width < TwoColumnMinWidth);

        // Phones: the Calories card, Manage food and the chart fill the screen, so the chart's card (the star row) takes what is
        // left and the goal rows sit just below the fold; on a short phone the chart stops at its minimum and the page scrolls
        Scroller.GetObservable(ScrollViewer.ViewportProperty).Subscribe(new Avalonia.Reactive.AnonymousObserver<Size>(_ => ApplyFold()));
        // 0.29 (C1): with nothing logged the week card is one line, so it doesn't stretch and the goal rows come up under it
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
            _vm = DataContext as CaloriesViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnVmChanged;
            ApplyFold();
        };

        // The desktop (frozen app, shown at the presentation): a wide window puts the last 7 days beside today's card
        SizeChanged += (_, e) => ApplyDesktopColumns(e.NewSize.Width >= DesktopTwoColumnMinWidth && GymApplication.Platform is not PhonePlatform);

        // 0.29.0 (phones): swipe an entry left to reveal its Delete. Tunnel, so the row sees the finger before its button
        MealsList.AddHandler(PointerPressedEvent, OnSwipePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        MealsList.AddHandler(PointerMovedEvent, OnSwipeMoved, RoutingStrategies.Tunnel);
        MealsList.AddHandler(PointerReleasedEvent, OnSwipeReleased, RoutingStrategies.Tunnel);
        MealsList.AddHandler(PointerCaptureLostEvent, OnSwipeLost, RoutingStrategies.Bubble);
        Scroller.ScrollChanged += (_, _) => { if (_swipe is null) CloseOpenRow(); };   // the page scrolled: an open row shuts

        // Enter submits, like the buttons
        TodayBox.KeyDown += (_, e) => Run(e, vm => vm.LogCommand);
        GoalBox.KeyDown += (_, e) => Run(e, vm => vm.SetCustomGoalCommand);
    }

    private CaloriesViewModel? _vm;

    private void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CaloriesViewModel.HasWeekData)) ApplyFold();
    }

    private bool WeekEmpty => _vm is { HasWeekData: false };

    private void ApplyFold()
    {
        FoldPage.MinHeight = _desktopColumns || WeekEmpty ? 0
            : System.Math.Max(0, Scroller.Viewport.Height - PhonePage.Margin.Top - PhonePage.RowSpacing);
        if (!_desktopColumns) WeekCard.MinHeight = WeekEmpty ? 0 : 150;
    }

    /// <summary>Wide desktop windows: the page is two columns, today's card, Manage food and the goal rows on the left and the
    /// last 7 days, taller, on the right. Anywhere else it is the phones' single column.</summary>
    private const double DesktopTwoColumnMinWidth = 900;
    private bool _desktopColumns;

    private void ApplyDesktopColumns(bool wide)
    {
        if (wide == _desktopColumns) return;
        _desktopColumns = wide;
        if (wide)
        {
            FoldCards.Children.Remove(WeekCard);
            PhonePage.Children.Add(WeekCard);
            Grid.SetColumn(WeekCard, 1);
            Grid.SetRow(WeekCard, 0);
            Grid.SetRowSpan(WeekCard, 2);
            WeekCard.MinHeight = 420;
            PhonePage.ColumnDefinitions = [new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(1, GridUnitType.Star)];
            PhonePage.MaxWidth = 1000;
            FoldPage.MinHeight = 0;
        }
        else
        {
            PhonePage.Children.Remove(WeekCard);
            Grid.SetColumn(WeekCard, 0);
            Grid.SetRow(WeekCard, 2);
            Grid.SetRowSpan(WeekCard, 1);
            FoldCards.Children.Add(WeekCard);
            PhonePage.ColumnDefinitions = [];
            PhonePage.MaxWidth = 560;
            ApplyFold();
        }
    }

    // ===== Swipe to delete (0.29.0, phones): the rules are SwipeToReveal's and SwipeRow's; this moves the row =====

    /// <summary>The finger on a row: where it started, what the movement turned out to be, and the last two positions (for
    /// a fling's speed).</summary>
    private (IPointer Pointer, Panel Row, Point Start, SwipeIntent Intent, Point Last, ulong LastTime, double Velocity)? _swipe;

    /// <summary>The row left open (its Delete showing), shut when another row is touched or the page scrolls.</summary>
    private Panel? _openRow;

    /// <summary>The gap between the Delete and the row's moved front.</summary>
    private const double DeleteGap = 8;

    private static Panel? SwipeRowOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Panel>().FirstOrDefault(p => p.Classes.Contains("swipeRow"));

    private static SwipeRow StateOf(Panel row)
    {
        if (row.Tag is SwipeRow state) return state;
        state = new SwipeRow();
        row.Tag = state;
        return state;
    }

    /// <summary>Puts the front where the row's state says, and sizes the Delete to the space it uncovers (at least its own
    /// width while showing, the whole row on a full swipe).</summary>
    private static void Show(Panel row, bool animate)
    {
        if (row.Children is not [Control delete, Control front]) return;
        var x = StateOf(row).Offset;
        var time = System.TimeSpan.FromMilliseconds(180);
        front.Transitions = animate
            ? [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = time, Easing = new CubicEaseOut() }]
            : null;
        delete.Transitions = animate ? [new DoubleTransition { Property = WidthProperty, Duration = time, Easing = new CubicEaseOut() }] : null;
        front.RenderTransform = TransformOperations.Parse(System.FormattableString.Invariant($"translateX({x:0.##}px)"));
        delete.Width = System.Math.Max(SwipeToReveal.RevealWidth - DeleteGap, -x - DeleteGap);
        // The Delete only exists while the row is moved, so it can't be reached by a tap or a screen reader when shut
        if (x < 0) delete.IsVisible = true;
        else if (animate) Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (StateOf(row).Offset >= 0) delete.IsVisible = false; }, time);
        else delete.IsVisible = false;
    }

    private void CloseOpenRow()
    {
        if (_openRow is { } open)
        {
            StateOf(open).Shut();
            Show(open, animate: true);
        }
        _openRow = null;
    }

    private void OnSwipePressed(object? sender, PointerPressedEventArgs e)
    {
        var row = SwipeRowOf(e.Source);
        if (_openRow is not null && _openRow != row) CloseOpenRow();
        if (row is not { DataContext: LoggedEntryViewModel { CanSwipe: true } } || StateOf(row).IsDeleting) return;
        // A tap on the Delete itself is the button's
        if (row.Children is [Control delete, _] && (e.Source as Visual)?.GetSelfAndVisualAncestors().Contains(delete) == true) return;
        StateOf(row).Begin();
        var at = e.GetPosition(MealsList);
        _swipe = (e.Pointer, row, at, SwipeIntent.Undecided, at, e.Timestamp, 0);
    }

    private void OnSwipeMoved(object? sender, PointerEventArgs e)
    {
        if (_swipe is not { } s || s.Pointer != e.Pointer) return;
        var at = e.GetPosition(MealsList);
        var d = at - s.Start;
        if (s.Intent == SwipeIntent.Undecided)
        {
            switch (SwipeToReveal.Decide(d.X, d.Y))
            {
                case SwipeIntent.Vertical:
                    _swipe = null;   // the page's scroll
                    return;
                case SwipeIntent.Undecided:
                    return;
            }
            // Clearly sideways: the row takes the finger, so the entry's button doesn't open and the page doesn't scroll
            s = s with { Intent = SwipeIntent.Horizontal };
            if (_openRow is not null && _openRow != s.Row) CloseOpenRow();
            e.Pointer.Capture(s.Row);
        }
        var ms = e.Timestamp > s.LastTime ? e.Timestamp - s.LastTime : 0;
        var velocity = ms > 0 ? (at.X - s.Last.X) / ms : s.Velocity;
        _swipe = s with { Last = at, LastTime = e.Timestamp, Velocity = velocity };
        e.PreventGestureRecognition();
        StateOf(s.Row).Move(d.X, s.Row.Bounds.Width);
        Show(s.Row, animate: false);
        e.Handled = true;
    }

    private void OnSwipeReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_swipe is not { } s || s.Pointer != e.Pointer) return;
        _swipe = null;   // before the capture goes, which would run OnSwipeLost
        if (s.Intent == SwipeIntent.Horizontal)
        {
            e.PreventGestureRecognition();
            End(s.Row, s.Velocity);
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        else if (StateOf(s.Row).IsOpen)
        {
            // A tap on an open row shuts it rather than opening the entry (the button lets go without a click)
            CloseOpenRow();
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void OnSwipeLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_swipe is not { } s || s.Pointer != e.Pointer) return;
        _swipe = null;
        if (s.Intent == SwipeIntent.Horizontal) End(s.Row, 0);
    }

    private void End(Panel row, double velocity)
    {
        var state = StateOf(row);
        var end = state.End(row.Bounds.Width, velocity);
        Show(row, animate: true);
        if (end == SwipeEnd.Open) _openRow = row;
        else if (_openRow == row) _openRow = null;
        // A full swipe: the Delete fills the row and the front slides off, then the entry goes the same way as the button's
        if (end == SwipeEnd.Delete && row.DataContext is LoggedEntryViewModel entry)
            Avalonia.Threading.DispatcherTimer.RunOnce(() => entry.DeleteCommand.Execute(null), System.TimeSpan.FromMilliseconds(200));
    }

    /// <summary>The revealed Delete, tapped: once per row, even with a full swipe on the way.</summary>
    private void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LoggedEntryViewModel entry } button || SwipeRowOf(button) is not { } row) return;
        if (!StateOf(row).TryDelete()) return;
        if (_openRow == row) _openRow = null;
        entry.DeleteCommand.Execute(null);
    }

    private void Run(KeyEventArgs e, System.Func<CaloriesViewModel, System.Windows.Input.ICommand> command)
    {
        if (e.Key != Key.Enter || DataContext is not CaloriesViewModel vm) return;
        var c = command(vm);
        if (c.CanExecute(null)) c.Execute(null);
    }
}

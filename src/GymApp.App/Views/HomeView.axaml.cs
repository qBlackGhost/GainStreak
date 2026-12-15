using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

public partial class HomeView : UserControl
{
    /// <summary>Below this content width the header and the streak hero stack.</summary>
    private const double CompactMaxWidth = 760;

    /// <summary>Below this width the dashboard cards drop to one column.</summary>
    private const double TwoColumnMinWidth = 860;

    private HomeViewModel? _vm;

    public HomeView()
    {
        InitializeComponent();
        Main.SizeChanged += (_, e) => Main.Classes.Set("compact", e.NewSize.Width < CompactMaxWidth);
        Cards.SizeChanged += (_, e) => LayOutCards(e.NewSize.Width);
        MainScroll.SizeChanged += (_, _) => FitCardio();
    }

    /// <summary>While cardio runs (0.28.0, draft 1A) its card grows to the bottom of the screen: the time and bar sit in the
    /// middle, the buttons low. The streak card above it changes height as the gauge goes, so this runs after layout and
    /// again a moment later.</summary>
    private void FitCardio()
    {
        if (!CardioBox.IsVisible) { CardioBox.MinHeight = 0; return; }
        if (CardioBox.TranslatePoint(new Point(0, 0), Main) is not { } top) return;
        var room = MainScroll.Bounds.Height - top.Y - Main.Margin.Bottom - 16;
        var min = System.Math.Max(380, room);
        if (System.Math.Abs(CardioBox.MinHeight - min) > 1) CardioBox.MinHeight = min;
    }

    private void FitCardioSoon()
    {
        Dispatcher.UIThread.Post(FitCardio, DispatcherPriority.Loaded);
        DispatcherTimer.RunOnce(FitCardio, System.TimeSpan.FromMilliseconds(150));
    }

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.LiveStarted -= OnLiveStarted;
            _vm.RingChanged -= OnRingChanged;
            _vm.RecentPrs.PropertyChanged -= OnPrsChanged;
        }
        _vm = DataContext as HomeViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmChanged;
            _vm.LiveStarted += OnLiveStarted;
            _vm.RingChanged += OnRingChanged;
            _vm.RecentPrs.PropertyChanged += OnPrsChanged;
        }
        PlaceTodayCard();
    }

    /// <summary>A workout started (0.28.0): show the top of the page. Posted after layout, so the new card is measured
    /// before the offset is set and the scroll isn't clamped to the old height.</summary>
    private void OnLiveStarted(object? sender, System.EventArgs e) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() => MainScroll.Offset = new Vector(0, 0), Avalonia.Threading.DispatcherPriority.Loaded);

    private int _scrollRun;

    /// <summary>An exercise was just completed (0.28.0, 2j): the page eases to the very top (about 0.4 s), and only then
    /// does the ring fill to its new value, so the fill is always seen. With reduce motion on, the page jumps to the top
    /// and the ring updates at once. Sets that don't finish an exercise move nothing.</summary>
    /// <summary>Releases the held fill; the first one of a workout shows the empty arc, then fills on the next tick.</summary>
    private void Fill()
    {
        if (_vm is not { } vm) return;
        vm.ReleaseFill();
        if (vm.FillPending) DispatcherTimer.RunOnce(vm.ApplyFill, System.TimeSpan.FromMilliseconds(90));
    }

    private void OnRingChanged(object? sender, System.EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_vm?.HoldingFill != true) return;
            var from = MainScroll.Offset.Y;
            _scrollRun++;
            if (from < 1) { Fill(); return; }
            if (_vm.ReduceMotion)
            {
                MainScroll.Offset = new Vector(0, 0);
                Fill();
                return;
            }
            // One step per screen refresh (the frame callback), not a timer: smooth, and it never queues extra work
            var top = TopLevel.GetTopLevel(this);
            if (top is null) { MainScroll.Offset = new Vector(0, 0); Fill(); return; }
            var id = ++_scrollRun;
            System.TimeSpan? t0 = null;
            const double ms = 420;
            void Step(System.TimeSpan now)
            {
                if (id != _scrollRun) return;   // a newer run took over
                t0 ??= now;
                var k = System.Math.Min(1, (now - t0.Value).TotalMilliseconds / ms);
                var eased = 1 - System.Math.Pow(1 - k, 3);   // ease-out
                MainScroll.Offset = new Vector(0, from * (1 - eased));
                if (k < 1) top.RequestAnimationFrame(Step);
                else Fill();
            }
            top.RequestAnimationFrame(Step);
        }, DispatcherPriority.Loaded);

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPointsGainVm(e.PropertyName);
        if (e.PropertyName is nameof(HomeViewModel.ShowDoneRow) or nameof(HomeViewModel.HasFoodLog)) PlaceTodayCard();
        if (e.PropertyName is nameof(HomeViewModel.IsCardio) or nameof(HomeViewModel.ShowGauge)) FitCardioSoon();
    }

    private bool _twoColumns;

    private void OnPrsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RecentPrsCardViewModel.HasAny) && _twoColumns) PlaceTodayCard();
    }

    /// <summary>Phones: the calories row, Recent PRs and Friends (Today's workout and the full calorie card aren't shown
    /// there since 0.29). In two columns (desktop): Calories and Friends side by side on top, then
    /// Recent PRs and Today's workout. The calories card that doesn't show goes last: the WrapPanel gives even a hidden
    /// child a column, which would leave a hole.</summary>
    private void PlaceTodayCard()
    {
        var children = Cards.Children;
        // Set in code, not with phoneOnly/wideOnly classes: those didn't take on these two cards on the phones
        var food = _vm?.HasFoodLog == true;
        CaloriesRow.IsVisible = food && !_twoColumns;
        FoodCard.IsVisible = food && _twoColumns;
        if (_twoColumns)
        {
            var calories = _vm?.HasFoodLog == true ? FoodCard : CaloriesCard;
            var hidden = calories == FoodCard ? CaloriesCard : FoodCard;
            // Without PRs, Today's workout takes their place on the left and the empty PRs card goes last too
            if (_vm?.RecentPrs.HasAny == false) Order(calories, FriendsCard, TodayCard, hidden, PrsCard, CaloriesRow);
            else Order(calories, FriendsCard, PrsCard, TodayCard, hidden, CaloriesRow);
            return;
        }

        // Phones (0.29 declutter H1, H5): the calories row, Recent PRs, Friends; the cards phones don't show go last
        Order(CaloriesRow, PrsCard, FriendsCard, CaloriesCard, FoodCard, TodayCard);
    }

    private void Order(params Control[] cards)
    {
        var children = Cards.Children;
        for (var i = 0; i < cards.Length; i++)
        {
            var at = children.IndexOf(cards[i]);
            if (at < 0 || at == i) continue;
            children.RemoveAt(at);
            children.Insert(i, cards[i]);
        }
    }

    /// <summary>Two equal columns of cards when there's room, otherwise one full-width column.</summary>
    private void LayOutCards(double width)
    {
        if (width <= 0) return;
        var two = width >= TwoColumnMinWidth;
        if (two != _twoColumns) { _twoColumns = two; PlaceTodayCard(); }
        var itemWidth = two ? (width - Cards.ItemSpacing) / 2 : width;
        if (double.IsNaN(Cards.ItemWidth) || System.Math.Abs(Cards.ItemWidth - itemWidth) > 0.5)
            Cards.ItemWidth = System.Math.Floor(itemWidth);
    }

    // Dashboard is this screen, so its nav item scrolls to the top instead of navigating
    private void OnScrollTop(object? sender, System.EventArgs e) => MainScroll.Offset = new Vector(0, 0);
}

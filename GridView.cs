using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.CustomControls;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using Godot;
using MelvorModLoader;

namespace BankGrid;

/// <summary>Where the empty spots of a bank tab are drawn.</summary>
public enum GridLines { FreeTabs, On, Off }

/// <summary>
/// Shows a bank tab as a free grid. The game's own item buttons do the work (clicks, selection, tooltips, quantities):
/// its grid is put in a scroll area and made tall enough to hold a button for every item, and each button is placed at
/// the spot its item has. While the bank is searched, and in tabs without a free grid, the game's own grid is left as it is.
/// </summary>
public sealed class GridView
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly PropertyInfo? s_inventory = typeof(ItemStackGridScroller).GetProperty("Inventory", Any);
    static readonly PropertyInfo? s_lockedIcon = typeof(ItemStackGridScroller).GetProperty("LockedIcon", Any);
    static readonly PropertyInfo? s_children = typeof(GridScroller<ItemStackButton>).GetProperty("Children", Any);
    static readonly PropertyInfo? s_ownScroll = typeof(GridScroller<ItemStackButton>).GetProperty("VerticalScroll", Any);
    static readonly PropertyInfo? s_scrollHelper = typeof(GridScroller<ItemStackButton>).GetProperty("ScrollHelper", Any);
    static readonly MethodInfo? s_gameDrop = typeof(ItemStackGridScroller).GetMethod("StackViewDragDroppedHandler", Any);
    static readonly MethodInfo? s_queueGrid = typeof(GridScroller<ItemStackButton>).GetMethod("QueueGridUpdate", Any);
    static readonly MethodInfo? s_forceChildren = typeof(GridScroller<ItemStackButton>).GetMethod("ForceChildUpdate", Any);

    /// <summary>True when this game version has all the parts the grid needs.</summary>
    public static bool Supported => s_inventory != null && s_children != null && s_ownScroll != null && s_scrollHelper != null
        && s_gameDrop != null && s_queueGrid != null && s_forceChildren != null;

    const int SpareRows = 2;
    /// <summary>The most rows a drag adds below the items, and how long it is held at the bottom before the first one.</summary>
    const int MaxGrowRows = 200;
    const ulong GrowAfterMs = 500;
    /// <summary>The bands at the top and bottom of the view where a drag scrolls it, and the one below it that counts as its bottom.</summary>
    const float EdgeScroll = 36, BelowEdge = 64;
    /// <summary>How fast a drag scrolls the view at its edges, in pixels per second, and the part of a pixel still to go.</summary>
    const double EdgeSpeed = 600;
    double _edgePart;

    readonly ItemStackGridScroller _grid;
    readonly ScrollContainer _scroll;
    Layouts _layouts = null!;
    readonly EventHandler<DragEventArgs> _gameDrop;
    readonly HashSet<ItemStackButton> _hooked = new();
    BankTabInventory? _tab;
    TabLayout? _layout;
    bool _free;
    int _drawnVersion = -1, _rows, _look;
    /// <summary>How many frames in a row a free tab was hidden because its items have no spots yet, and the most it may be.</summary>
    int _hidden;
    const int MaxHidden = 15;
    /// <summary>The rows the grid has without a group's preview: the only ones an item can be dropped in.</summary>
    int _baseRows, _landWidth;
    Vector2 _size;
    /// <summary>How many frames in a row the size stayed the same, and how many it must on a new page: its first width may be a passing one.</summary>
    int _steady;
    const int SteadyWhenNew = 4;
    GridLines _lines;
    (Vector2 Size, double Scroll, int Items) _drawn;
    Cell? _hover;
    /// <summary>The items being dragged, known by their id: their place in the tab may change on the way.</summary>
    List<string>? _dragged;
    /// <summary>True while a drag goes on that started in another tab or in search results: its index means nothing here.</summary>
    bool _foreignDrag;
    /// <summary>True once the drag that goes on was seen; _dragTab is then the tab it started in (null: search results).</summary>
    bool _dragKnown;
    /// <summary>True after the drag that goes on was dropped: what it carried is not read again from its index.</summary>
    bool _dropped;
    /// <summary>True while the spot under the mouse is the last row in view because the mouse is just below the grid.</summary>
    bool _hoverBelow;
    /// <summary>Empty rows added while a drag was held at the bottom: room to move items further down.</summary>
    int _dragGrow;
    int _holdRows;          // (rows still in view after a drag grew the grid: kept until scrolled away from)
    ulong _edgeSince;
    /// <summary>For the drag debug log: how far the last Tick got, and the last answer to whether a drop can go here.</summary>
    string _stage = "";
    bool? _lastCan;
    BankTabInventory? _dragTab;
    /// <summary>Where the items dragged land when they are dropped on the spot under the mouse.</summary>
    HashSet<Cell> _landing = new();
    /// <summary>Drawn over the buttons while an item is dragged: where it can go.</summary>
    readonly Control _overlay = new() { Name = "BankGridOverlay", MouseFilter = Control.MouseFilterEnum.Ignore };

    public GridView(ItemStackGridScroller grid)
    {
        _grid = grid;
        _gameDrop = (EventHandler<DragEventArgs>)Delegate.CreateDelegate(typeof(EventHandler<DragEventArgs>), grid, s_gameDrop!);
        Node parent = grid.GetParent();
        int at = grid.GetIndex();
        _scroll = new ScrollContainer { Name = "BankGridScroll", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        Modes(ScrollContainer.ScrollMode.Disabled, ScrollContainer.ScrollMode.Disabled);
        parent.RemoveChild(grid);
        parent.AddChild(_scroll);
        parent.MoveChild(_scroll, at);
        _scroll.AddChild(grid);
        grid.SizeFlagsHorizontal = grid.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        // (internal: the game goes by the place of a button among the grid's children; last, so it is drawn over them)
        grid.AddChild(_overlay, false, Node.InternalMode.Back);
        // (as large as the grid, which a plain Control leaves to its anchors: Godot skips drawing a Control whose own
        // rectangle is out of view, and one with no size is just its top-left corner, which scrolls out of view first)
        _overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlay.Draw += DrawTargets;
        grid.Draw += DrawSpots;
        grid.GuiInput += Input;
        grid.MouseExited += ClearTip;
        grid.SetDragForwarding(Callable.From<Vector2, Variant>(_ => default), Callable.From<Vector2, Variant, bool>(CanDrop), Callable.From<Vector2, Variant>(Drop));
    }

    public bool Alive => GodotObject.IsInstanceValid(_grid) && GodotObject.IsInstanceValid(_scroll);
    public ItemStackGridScroller Grid => _grid;
    /// <summary>The number of columns that fit, 0 until the bank was shown.</summary>
    public int Cols { get; private set; }

    public Layouts Layouts
    {
        set
        {
            if (_layouts == value) return;
            _layouts = value;
            _tab = null;
            _layout = null;
            // (a drag in another character's bank does not carry over)
            _dragged = null;
            _hover = null;
            _dragTab = null;
            (_dragGrow, _holdRows, _edgeSince) = (0, 0, 0);
            _dragKnown = _foreignDrag = _grid.IsInsideTree() && _grid.GetViewport().GuiIsDragging();
            DragLog.Line($"layouts set (another bank or character); dragging={_dragKnown}");
            _overlay.QueueRedraw();
        }
    }

    Vector2 Step => _grid.ChildSize + _grid.ChildMargins;
    IReadOnlyList<ItemStackButton> Buttons => (IReadOnlyList<ItemStackButton>)s_children!.GetValue(_grid)!;
    ScrollBar OwnScroll => (ScrollBar)s_ownScroll!.GetValue(_grid)!;
    bool Fixed => _tab == null || _tab.IsConfigurationLocked;
    Vector2 PositionOf(Cell c) => _grid.ChildMargins + new Vector2(c.Col, c.Row) * Step;

    /// <summary>How many columns fit next to the scroll bar.</summary>
    int FittingCols => Math.Max(1, (int)((_scroll.Size.X - _scroll.GetVScrollBar().GetCombinedMinimumSize().X - _grid.ChildMargins.X) / Step.X));

    Cell CellAt(Vector2 p)
    {
        Vector2 c = ((p - _grid.ChildMargins / 2) / Step).Floor();
        return new Cell(Math.Max(0, (int)c.Y), Math.Max(0, (int)c.X));
    }

    /// <summary>Once per frame: follows the tab that is shown, the size of the window and what the tab holds.</summary>
    public void Tick(GridLines lines, bool off = false)
    {
        _stage = "start";
        try { TickBody(lines, off); }
        finally { Trace(); }
    }

    void TickBody(GridLines lines, bool off)
    {
        var tab = s_inventory!.GetValue(_grid) as BankTabInventory;
        bool free = !off && tab != null && _layouts.IsFree(tab);
        if (!free) Hide(false);
        if (free != _free) Switch(free);
        if (lines != _lines || _look != s_look) { _lines = lines; _look = s_look; _grid.QueueRedraw(); _overlay.QueueRedraw(); }
        if (_grid.IsInsideTree()) TrackDrag(tab);
        else EndDrag();   // (a drag that ends while the page is away is not seen ending)
        if (!_scroll.IsInsideTree() || !_scroll.IsVisibleInTree()) { _stage = "hidden"; return; }
        // (a new page has no size yet, or one that still changes: every item would end up in the first column)
        _steady = _scroll.Size == _size ? _steady + 1 : 0;
        bool settled = _steady >= (Cols == 0 ? SteadyWhenNew : 1) && _scroll.Size.X >= _scroll.GetVScrollBar().GetCombinedMinimumSize().X + _grid.ChildMargins.X + Step.X;
        _size = _scroll.Size;
        if (!settled) { _stage = "settling"; return; }
        Cols = FittingCols;
        if (!free)
        {
            _stage = "not free";
            var now = (_grid.Size, OwnScroll.Value, _grid.ChildCount);
            if (lines == GridLines.On && now != _drawn) { _drawn = now; _grid.QueueRedraw(); }
            return;
        }
        if (tab != _tab)
        {
            // (a drag that started in another tab does not carry over)
            _tab = tab;
            _drawnVersion = -1;
            _hover = null;
            _holdRows = 0;
            ClearTip();
            _overlay.QueueRedraw();
            DragLog.Line($"tab shown: {Name(tab)}");
        }
        _stage = "free";
        _layout = _layouts.Of(_tab!, FittingCols);
        Fit();
        FollowDrag();
        if (_hover is { } over && GroupWidth(over) != _landWidth) Land();   // (the window was resized)
        if (_drawnVersion != _layouts.Version) { _drawnVersion = _layouts.Version; _grid.QueueRedraw(); Land(); }
    }

    /// <summary>
    /// Every frame, also while the page is hidden or settling: notes the tab a drag starts in, whether the tab shown is
    /// another one, and forgets it all when the drag ends. The items dragged are kept by id, also while another tab is
    /// shown, so coming back to the tab the drag started in still moves them.
    /// </summary>
    void TrackDrag(BankTabInventory? tab)
    {
        if (!_grid.GetViewport().GuiIsDragging()) { DropJustBelow(); EndDrag(); return; }
        if (!_dragKnown)
        {
            _dragKnown = true;
            // (the index of a search result is not a place in a tab)
            _dragTab = _grid.Query == null ? tab : null;
            // (what is dragged, read at once: items coming into the tab may shift the index)
            if (_dragTab != null && _grid.GetViewport().GuiGetDragData() is var data && data.VariantType == Variant.Type.Object
                && data.AsGodotObject() is DragData d && d.Group == _grid.StackDragGroup && ItemsAt(_dragTab, d.Index) is { Count: > 0 } items)
                _dragged = items;
            DragLog.Line($"drag start: tab={Name(_dragTab)} search={_grid.Query != null} dragged={_dragged?.Count ?? 0}");
        }
        bool foreign = _dragTab == null || tab != _dragTab;
        if (foreign == _foreignDrag) return;
        _foreignDrag = foreign;
        DragLog.Line($"drag foreign={foreign}: shown={Name(tab)} started in={Name(_dragTab)}");
        _hover = null;
        _overlay.QueueRedraw();
    }

    void EndDrag()
    {
        if (!_dragKnown && _dragged == null && !_dropped) return;
        DragLog.Line($"drag end: grow={_dragGrow} dropped={_dropped}");
        LetGrowGo();   // (first: it goes by whether the drag is in the tab shown)
        (_dragKnown, _dragTab, _dragged, _foreignDrag, _dropped, _hover, _hoverBelow) = (false, null, null, false, false, null, false);
        _landing = new();
        _overlay.QueueRedraw();
    }

    /// <summary>Notes what is dragged as soon as a drag starts, and the spot under the mouse while it lasts.</summary>
    void FollowDrag()
    {
        Viewport viewport = _grid.GetViewport();
        if (!viewport.GuiIsDragging()) { SetHover(null); return; }
        if (_dragged == null && !_dropped && viewport.GuiGetDragData() is var data && IsOurs(data) && data.AsGodotObject() is DragData d
            && ItemsAt(_tab, d.Index) is { Count: > 0 } items)
        {
            _dragged = items;
            _overlay.QueueRedraw();
        }
        if (_dragged == null || _foreignDrag) { _edgeSince = 0; SetHover(null); return; }
        ScrollAtEdges();
        SetHover(MouseCell());
        _hoverBelow = _hover != null && JustBelow(_scroll.GetLocalMousePosition());
    }

    /// <summary>
    /// The spot under the mouse a drop goes to, read now: Godot passes the place of the last mouse move, but the view
    /// may have scrolled since. Only where the grid gets the drop: not over the scroll bar, nor past the edges.
    /// </summary>
    Cell? MouseCell() => MouseInGrid() is { } at && Lowest(CellAt(at)) is var cell && CanGoTo(cell) ? cell : null;

    /// <summary>
    /// Where the mouse is on the grid: over the drop area, or just below it (over the horizontal scroll bar or the
    /// bank's frame), which counts as the last row in view, so holding at the bottom does not need a steady hand.
    /// </summary>
    Vector2? MouseInGrid()
    {
        Vector2 mouse = _scroll.GetLocalMousePosition(), at = _grid.GetLocalMousePosition();
        if (JustBelow(mouse)) return at with { Y = at.Y - (mouse.Y - (DropSize.Y - 1)) };
        return InDropArea(mouse) ? at : null;
    }

    /// <summary>The scroll area without its scroll bars.</summary>
    Vector2 DropSize
    {
        get
        {
            HScrollBar under = _scroll.GetHScrollBar();
            return new Vector2(_scroll.Size.X - _scroll.GetVScrollBar().Size.X, _scroll.Size.Y - (under.Visible ? under.Size.Y : 0));
        }
    }

    bool InDropArea(Vector2 mouse) => new Rect2(Vector2.Zero, DropSize).HasPoint(mouse);

    bool JustBelow(Vector2 mouse) => mouse.X >= 0 && mouse.X < DropSize.X && mouse.Y >= DropSize.Y && mouse.Y < _scroll.Size.Y + BelowEdge;

    /// <summary>A drag let go just below the grid, where nothing takes it: the items go where the preview showed them.</summary>
    void DropJustBelow()
    {
        if (!_hoverBelow || _hover is not { } to || _dragged == null || _dropped || _foreignDrag || !_free || _layout == null || Fixed || !Current) return;
        if (_grid.GetViewport().GuiIsDragSuccessful()) return;   // (something else took it)
        // (let go there, not called off, with Escape or otherwise, while the button is still held)
        if (Godot.Input.IsMouseButtonPressed(MouseButton.Left) || !JustBelow(_scroll.GetLocalMousePosition())) return;
        DragLog.Line($"let go just below the grid: to {C(to)}");
        MoveTo(-1, to);
    }

    void Switch(bool free)
    {
        DragLog.Line($"free grid {(free ? "on" : "off")}");
        _free = free;
        ClearTip();
        _hover = null;   // (what is dragged is kept: the tab it started in may come back)
        _overlay.QueueRedraw();
        _tab = null;
        _layout = null;
        _scroll.ScrollVertical = _scroll.ScrollHorizontal = 0;
        if (!free)
        {
            Modes(ScrollContainer.ScrollMode.Disabled, ScrollContainer.ScrollMode.Disabled);
            _grid.CustomMinimumSize = Vector2.Zero;
            foreach (ItemStackButton b in _hooked.Where(GodotObject.IsInstanceValid))
            {
                b.DragDropped -= DroppedOnItem;
                b.DragDropped += _gameDrop;
                // (as the game has them: search results can be dragged to another tab, but nothing dropped on them)
                bool open = s_inventory!.GetValue(_grid) is StackableInventory { IsConfigurationLocked: false };
                b.CanDrop = open && _grid.Query == null;
                b.CanDrag = open || _grid.Query is { Tab.IsConfigurationLocked: false };
            }
            _hooked.Clear();
        }
        s_queueGrid!.Invoke(_grid, null);
        s_forceChildren!.Invoke(_grid, null);
        _grid.QueueRedraw();
    }

    void Modes(ScrollContainer.ScrollMode vertical, ScrollContainer.ScrollMode horizontal)
    {
        if (_scroll.VerticalScrollMode != vertical) _scroll.VerticalScrollMode = vertical;
        if (_scroll.HorizontalScrollMode != horizontal) _scroll.HorizontalScrollMode = horizontal;
    }

    /// <summary>The game's grid as large as the spots in use, with some spare rows; its own scroll bar out of the way.</summary>
    void Fit()
    {
        int fitting = FittingCols;
        int cols = Math.Max(fitting, _layout!.Cols);
        // (rows added while a drag is held at the bottom edge come after those, so each one shows; not in another tab. Once
        // the drag is over, the rows still in view stay until the view leaves them, so it does not jump)
        if (_dragGrow == 0 && _holdRows > 0)
        {
            HScrollBar under = _scroll.GetHScrollBar();
            float seen = _scroll.ScrollVertical + _scroll.Size.Y - (under.Visible ? under.Size.Y : 0) - _grid.ChildMargins.Y - 2;
            _holdRows = Math.Min(_holdRows, (int)Math.Ceiling(seen / Step.Y));
        }
        _baseRows = Math.Max(Math.Max(_layout.Rows + SpareRows, (int)((_scroll.Size.Y - _grid.ChildMargins.Y) / Step.Y)) + (_foreignDrag ? 0 : _dragGrow), _holdRows);
        // (while a group is dragged, rows for all of it after the last one it can start in: the same for the whole drag,
        // so the grid does not jump; every row after the last item is empty, so the group always fits)
        // (as tall as the group, or as many rows as it fills when items are pushed on)
        int extra = _dragged is { Count: > 1 } group && !_foreignDrag ? Math.Max(_layout.Height(group), (group.Count + fitting - 1) / fitting) : 0;
        int rows = _baseRows + extra;
        if (rows != _rows) { _rows = rows; _overlay.QueueRedraw(); }
        Modes(ScrollContainer.ScrollMode.ShowAlways, cols > fitting ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.ShowNever);
        ScrollBar bar = OwnScroll;
        // (the game keeps room for its own bar: that much wider, or a column would be lost)
        var size = new Vector2(_grid.ChildMargins.X + cols * Step.X + bar.Size.X + 1, _grid.ChildMargins.Y + _rows * Step.Y + 1);
        if (_grid.CustomMinimumSize != size) { _grid.CustomMinimumSize = size; _grid.QueueRedraw(); }
        if (bar.Visible) bar.Visible = false;
        var helper = (ScrollHelper)s_scrollHelper!.GetValue(_grid)!;
        if (helper.VScrollEnabled) helper.VScrollEnabled = false;
    }

    /// <summary>Right before the frame is drawn, after the game placed its buttons: each one goes to the spot of its item.</summary>
    public void Place()
    {
        if (!_free || !_scroll.IsInsideTree() || !_scroll.IsVisibleInTree()) return;
        // (a page just opened: nothing rather than the game's own order, but not for long, should it never settle)
        Hide(_layout == null && _hidden < MaxHidden);
        if (_layout == null) return;
        _hidden = 0;
        if (s_inventory!.GetValue(_grid) != _tab) return;   // (a search or another tab since Tick)
        bool isFixed = Fixed;
        foreach (ItemStackButton b in Buttons)
        {
            if (_hooked.Add(b))
            {
                b.DragDropped -= _gameDrop;
                b.DragDropped += DroppedOnItem;
            }
            if (!b.Visible || b.Stack is not { } stack || !_layout.Cells.TryGetValue(stack.Item.Id, out Cell cell)) continue;
            Vector2 p = PositionOf(cell);
            if (b.Position != p) b.Position = p;
            b.CanDrag = !isFixed && !stack.IsLocked;
            b.CanDrop = !isFixed && !stack.IsLocked;
        }
    }

    /// <summary>See-through rather than not Visible, so it still gets its size.</summary>
    void Hide(bool hide)
    {
        if (hide) _hidden++;
        else if (_layout != null || !_free) _hidden = 0;
        var look = new Color(1, 1, 1, hide ? 0 : 1);
        if (_scroll.Modulate != look) _scroll.Modulate = look;
    }

    // ---------------------------------------------------------------- moving items

    /// <summary>True when the grid shows the tab it knows, and the game is not computing offline progress.</summary>
    bool Current => !GameAccess.IsComputingOffline && s_inventory!.GetValue(_grid) == _tab;

    bool IsOurs(Variant data) => !Fixed && !_foreignDrag && Current && data.VariantType == Variant.Type.Object && data.AsGodotObject() is DragData d && d.Group == _grid.StackDragGroup;

    bool CanDrop(Vector2 at, Variant data)
    {
        bool can = _free && _layout != null && IsOurs(data) && MouseCell() != null;
        if (DragLog.On && can != _lastCan)
        {
            _lastCan = can;
            DragLog.Line($"can drop: {can} at=({at.X:F0},{at.Y:F0}) at-cell={C(CellAt(at))} mouse-cell={C(MouseCell())} ours={IsOurs(data)}");
        }
        return can;
    }

    /// <summary>
    /// Below the rows a drop can start in (over the rows added to show all of a group), the last of them, in the same
    /// column, so the preview stays. (A drop can also go to an item's spot: between buttons it swaps, as the highlight shows.)
    /// </summary>
    Cell Lowest(Cell cell) => cell.Row >= _baseRows ? cell with { Row = _baseRows - 1 } : cell;

    /// <summary>An empty spot, or one with an item to swap with; not a locked item, nor a spot kept for one.</summary>
    bool CanGoTo(Cell cell, HashSet<string>? locked = null)
    {
        if (cell.Row >= _baseRows || cell.Col >= Math.Max(FittingCols, _layout!.Cols)) return false;
        return _layout.At(cell) is not { } item || !(locked?.Contains(item) ?? _layouts.Kept(item) != null);
    }

    void Drop(Vector2 at, Variant data)
    {
        DragLog.Line($"drop on the grid: at=({at.X:F0},{at.Y:F0}) at-cell={C(CellAt(at))} mouse-cell={C(MouseCell())} hover={C(_hover)}");
        if (CanDrop(at, data) && MouseCell() is { } cell && data.AsGodotObject() is DragData d) MoveTo(d.Index, cell);
    }

    void DroppedOnItem(object? sender, DragEventArgs e)
    {
        if (_free && _layout != null && !Fixed && !_foreignDrag && Current && e.FromGroup == _grid.StackDragGroup && sender is ItemStackButton { Stack: { } on } && _layout.Cells.TryGetValue(on.Item.Id, out Cell cell))
        {
            DragLog.Line($"drop on an item at {C(cell)} hover={C(_hover)}");
            MoveTo(e.From, cell);
        }
        else DragLog.Line($"drop on an item, left to the game: from={e.From} group-ours={e.FromGroup == _grid.StackDragGroup} foreign={_foreignDrag}");
    }

    /// <summary>The item dragged goes to the spot, or everything selected when it is one of several selected items.</summary>
    void MoveTo(int from, Cell to)
    {
        if (_tab != null && (_dragged ?? ItemsAt(_tab, from)) is { Count: > 0 } items)
        {
            DragLog.Line($"move {items.Count} item(s) to {C(to)} width={GroupWidth(to)} tab={Name(_tab)}");
            _layouts.Move(_tab, items, to, FittingCols, GroupWidth(to));
        }
        // (the preview is done: the layout it was worked out on has changed)
        _dragged = null;
        _dropped = true;
        LetGrowGo();
        SetHover(null);
    }

    /// <summary>A group wraps at the visible width, or at the grid's when it is dropped in a column past it.</summary>
    int GroupWidth(Cell to) => to.Col < FittingCols ? FittingCols : Math.Max(FittingCols, _layout!.Cols);

    static List<string> ItemsAt(BankTabInventory? tab, int index)
    {
        if (tab == null || index < 0 || index >= tab.Stacks.Count) return new();
        string grabbed = tab.Stacks[index].Item.Id;
        // (the one grabbed first: the group keeps its shape around it)
        return tab.IsStackAtIndexSelected(index) && tab.SelectedStackCount > 1
            ? tab.Stacks.Where(s => s.IsSelected).Select(s => s.Item.Id).OrderBy(id => id != grabbed).ToList()
            : new() { grabbed };
    }

    /// <summary>The rows a drag added go, except those in view, which go as the view leaves them.</summary>
    void LetGrowGo()
    {
        // (also the rows that showed all of a group; Fit brings it down to the rows in view; not in another tab)
        if ((_dragGrow > 0 || _rows > _baseRows) && !_foreignDrag) _holdRows = int.MaxValue;
        _dragGrow = 0;
        _edgeSince = 0;
    }

    /// <summary>The whole pixels to scroll in this frame, the same speed at any frame rate (a long hitch does not jump).</summary>
    int EdgeStep()
    {
        _edgePart += EdgeSpeed * Math.Min(_grid.GetProcessDeltaTime(), 0.1);
        int step = (int)_edgePart;
        _edgePart -= step;
        return step;
    }

    void ScrollAtEdges()
    {
        Vector2 mouse = _scroll.GetLocalMousePosition();
        if (mouse.X < 0 || mouse.X > _scroll.Size.X) { _edgeSince = 0; return; }
        if (mouse.Y < EdgeScroll && mouse.Y > -EdgeScroll) _scroll.ScrollVertical -= EdgeStep();
        else if (mouse.Y > DropSize.Y - EdgeScroll && mouse.Y < _scroll.Size.Y + BelowEdge)
        {
            _scroll.ScrollVertical += EdgeStep();
            // (held a moment at the bottom of the grid, or just below it, with its end in view: one more empty row each time
            // the view comes within a row of the end, so it scrolls on at its own pace without stopping, and items can go
            // further down; a short pause on the last row to drop there adds none. The wait starts with the end in view, and
            // goes on while the mouse stays here, also while the view catches up with a row just added)
            if (_dragged == null || _foreignDrag || MouseInGrid() == null) { _edgeSince = 0; return; }
            bool nearEnd = _scroll.ScrollVertical + DropSize.Y >= _grid.CustomMinimumSize.Y - Step.Y;
            ulong now = Time.GetTicksMsec();
            if (_edgeSince == 0)
            {
                if (!nearEnd) return;
                _edgeSince = now;
            }
            if (nearEnd && _dragGrow < MaxGrowRows && now - _edgeSince >= GrowAfterMs)
            {
                _dragGrow++;
                DragLog.Line($"row added: grow={_dragGrow}");
            }
            return;
        }
        _edgeSince = 0;
    }

    // ---------------------------------------------------------------- drag debug log

    /// <summary>While a drag goes on: the state of the grid, a line whenever it changes.</summary>
    void Trace()
    {
        if (!DragLog.On) return;
        try
        {
            if (!_grid.IsInsideTree() || !_grid.GetViewport().GuiIsDragging()) { _lastCan = null; return; }
            Vector2 m = _scroll.GetLocalMousePosition(), g = MouseInGrid() ?? _grid.GetLocalMousePosition();
            Cell raw = CellAt(g), low = Lowest(raw);
            ScrollBar bar = _scroll.GetVScrollBar();
            string why = _layout == null ? "no layout" : MouseInGrid() == null ? "outside" : low.Row >= _baseRows ? "below"
                : low.Col >= Math.Max(FittingCols, _layout.Cols) ? "right" : !CanGoTo(low) ? "locked" : "ok";
            long edge = _edgeSince > 0 ? (long)(Time.GetTicksMsec() - _edgeSince) : -1;
            var shown = s_inventory!.GetValue(_grid) as BankTabInventory;
            DragLog.State($"{_stage} | tab={Name(_tab)} shown={Name(shown)} free={_free} current={Current} foreign={_foreignDrag} dragged={_dragged?.Count ?? -1} dropped={_dropped} | mouse=({m.X:F0},{m.Y:F0}) cell={C(raw)} why={why} hover={C(_hover)} under-grid={_hoverBelow} landing={_landing.Count} | rows={_rows} base={_baseRows} item-rows={_layout?.Rows ?? -1} grow={_dragGrow} hold={_holdRows} edge-ms={edge} | scroll={_scroll.ScrollVertical} max={bar.MaxValue:F0} page={bar.Page:F0} gridH={_grid.Size.Y:F0} minH={_grid.CustomMinimumSize.Y:F0} overlayH={_overlay.Size.Y:F0} viewH={_scroll.Size.Y:F0} step={Step.Y:F0}");
        }
        catch (Exception e) { DragLog.Line($"trace failed: {e.Message}"); }
    }

    static string Name(BankTabInventory? tab) => tab == null ? "-" : $"\"{tab.Label}\"({tab.Stacks.Count})";
    static string C(Cell? cell) => cell is { } c ? $"{c.Row},{c.Col}" : "-";

    void SetHover(Cell? cell)
    {
        if (_hover == cell) return;
        _hover = cell;
        Land();
    }

    /// <summary>Works out where the items dragged land (several fill the free spots from the one under the mouse on).</summary>
    void Land()
    {
        _landWidth = _hover is { } h && _layout != null ? GroupWidth(h) : 0;
        _landing = _hover is not { } at || _dragged == null || _layout == null ? new()
            : _dragged.Count > 1 ? _layout.GroupSpots(_dragged, at, _layouts.LockedIds().Contains, _landWidth).ToHashSet() : new() { at };
        _overlay.QueueRedraw();
    }

    // ---------------------------------------------------------------- empty and kept spots

    static readonly StyleBoxFlat s_empty = Box();
    // (while dragging: an empty spot, an item to swap with, a spot that is taken, the one under the mouse)
    static readonly StyleBoxFlat s_open = Box(), s_swap = Box(), s_taken = Box(), s_target = Box();
    /// <summary>Goes up with every change of the grid's color or brightness.</summary>
    static int s_look;

    /// <summary>The color of the grid, and its brightness in percent. The spot under the mouse follows it too, several times brighter than the others.</summary>
    public static void SetLook(Color color, int brightness)
    {
        float b = brightness / 100f;
        Set(s_empty, 0.0175f * b, 0.049f * b);
        Set(s_open, 0.056f * b, 0.245f * b);
        Set(s_swap, 0, 0.245f * b);
        Set(s_target, Math.Max(0.05f, 0.25f * b), Math.Max(0.3f, 0.9f * b));   // (always enough to see where the item lands)
        (s_taken.BgColor, s_taken.BorderColor) = (new Color(0, 0, 0, 0.5f), new Color(0, 0, 0, 0));
        s_look++;

        void Set(StyleBoxFlat box, float fill, float border) =>
            (box.BgColor, box.BorderColor) = (new Color(color, Math.Min(1, fill)), new Color(color, Math.Min(1, border)));
    }

    static StyleBoxFlat Box()
    {
        var box = new StyleBoxFlat();
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(4);
        return box;
    }

    void DrawSpots()
    {
        if (!_free) { if (_lines == GridLines.On) DrawEmpty(); return; }
        if (_layout == null) return;
        int cols = Math.Max(FittingCols, _layout.Cols);
        HashSet<string> here = _tab!.Stacks.Select(s => s.Item.Id).ToHashSet();
        for (int r = 0; r < _rows; r++)
            for (int c = 0; c < cols; c++)
            {
                var cell = new Cell(r, c);
                var rect = new Rect2(PositionOf(cell), _grid.ChildSize);
                string? item = _layout.At(cell);
                if (item != null && here.Contains(item)) continue;
                if (_lines != GridLines.Off) _grid.DrawStyleBox(s_empty, rect);
                if (item == null || _layouts.Kept(item) is not { } kept) continue;
                Vector2 size = _grid.ChildSize * 0.7f;
                if (kept.Icon is { } icon) _grid.DrawTextureRect(icon, new Rect2(rect.Position + (rect.Size - size) / 2, size), false, new Color(1, 1, 1, 0.25f));
                if (s_lockedIcon?.GetValue(_grid) is Texture2D key) _grid.DrawTextureRect(key, new Rect2(rect.Position + new Vector2(rect.Size.X - 18, 2), new Vector2(16, 16)), false, new Color(1, 1, 1, 0.5f));
            }
    }

    /// <summary>The empty spots after the last item in the game's own grid, which scrolls by itself.</summary>
    void DrawEmpty()
    {
        ScrollBar bar = OwnScroll;
        int cols = Math.Max(1, (int)((_grid.Size.X - bar.Size.X - _grid.ChildMargins.X) / Step.X));
        for (int r = _grid.ChildCount / cols; ; r++)
        {
            float y = PositionOf(new Cell(r, 0)).Y - (float)bar.Value;
            if (y >= _grid.Size.Y) return;
            for (int c = 0; c < cols; c++)
                if (r * cols + c >= _grid.ChildCount) _grid.DrawStyleBox(s_empty, new Rect2(PositionOf(new Cell(r, c)).X, y, _grid.ChildSize));
        }
    }

    /// <summary>The light grid while an item is dragged: every spot it can go to, with locked ones darkened.</summary>
    void DrawTargets()
    {
        if (!_free || _layout == null || _dragged == null || _foreignDrag) return;
        int cols = Math.Max(FittingCols, _layout.Cols);
        HashSet<string> locked = _layouts.LockedIds();   // (once, not for every spot)
        // (several items: the spot of each one, as they will land; one item: the spot under the mouse)
        HashSet<Cell> landing = _hover == null ? new() : _landing;
        for (int r = 0; r < _rows; r++)
            for (int c = 0; c < cols; c++)
            {
                var cell = new Cell(r, c);
                if (r >= _baseRows)
                {
                    // (rows for the end of a group: it can land there, and starts in the last row above when dropped there)
                    _overlay.DrawStyleBox(landing.Contains(cell) ? s_target : s_open, new Rect2(PositionOf(cell), _grid.ChildSize));
                    continue;
                }
                StyleBoxFlat box = !CanGoTo(cell, locked) ? s_taken : landing.Contains(cell) ? s_target : _layout.At(cell) == null ? s_open : s_swap;
                _overlay.DrawStyleBox(box, new Rect2(PositionOf(cell), _grid.ChildSize));
            }
    }

    /// <summary>A spot kept for a locked item that ran out: named by its tooltip, given up with a right-click.</summary>
    void Input(InputEvent e)
    {
        if (!_free || _layout == null || e is not InputEventMouse mouse || !Current) return;
        string? item = _layout.At(CellAt(mouse.Position));
        bool kept = item != null && !_layouts.IsHere(_tab!, item);
        if (e is InputEventMouseMotion)
        {
            string tip = kept && _layouts.Kept(item!) is { } i
                ? string.Format(Lang.T("Kept for {0}, which is locked. Right-click to free this spot."), i.DisplayName.GetPluralText(1)) : "";
            if (_grid.TooltipText != tip) _grid.TooltipText = tip;
        }
        else if (kept && !Fixed && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            _layouts.Free(_tab!, item!);
            ClearTip();
            _grid.AcceptEvent();
        }
    }

    void ClearTip()
    {
        if (_grid.TooltipText != "") _grid.TooltipText = "";
    }
}

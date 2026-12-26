using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.CustomControls;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using Godot;

namespace BankGrid;

/// <summary>
/// Shows a bank tab as a free grid. The game's own item buttons do the work (clicks, selection, tooltips, quantities):
/// its grid is put in a scroll area and made tall enough to hold a button for every item, and each button is placed at
/// the spot its item has. While the bank is searched, and when switched off, the game's own grid is left as it is.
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
    const float EdgeScroll = 36;

    readonly ItemStackGridScroller _grid;
    readonly ScrollContainer _scroll;
    Layouts _layouts = null!;
    readonly EventHandler<DragEventArgs> _gameDrop;
    readonly HashSet<ItemStackButton> _hooked = new();
    BankTabInventory? _tab;
    TabLayout? _layout;
    bool _free;
    int _drawnVersion = -1, _rows;
    Cell? _hover;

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
        grid.Draw += DrawSpots;
        grid.GuiInput += Input;
        grid.SetDragForwarding(Callable.From<Vector2, Variant>(_ => default), Callable.From<Vector2, Variant, bool>(CanDrop), Callable.From<Vector2, Variant>(Drop));
    }

    public bool Alive => GodotObject.IsInstanceValid(_grid) && GodotObject.IsInstanceValid(_scroll);
    public ItemStackGridScroller Grid => _grid;

    public Layouts Layouts
    {
        set
        {
            if (_layouts == value) return;
            _layouts = value;
            _tab = null;
            _layout = null;
        }
    }

    Vector2 Step => _grid.ChildSize + _grid.ChildMargins;
    IReadOnlyList<ItemStackButton> Buttons => (IReadOnlyList<ItemStackButton>)s_children!.GetValue(_grid)!;
    bool Fixed => _tab == null || _tab.IsConfigurationLocked;
    Vector2 PositionOf(Cell c) => _grid.ChildMargins + new Vector2(c.Col, c.Row) * Step;

    /// <summary>How many columns fit next to the scroll bar.</summary>
    int FittingCols => Math.Max(1, (int)((_scroll.Size.X - _scroll.GetVScrollBar().Size.X - _grid.ChildMargins.X) / Step.X));

    Cell CellAt(Vector2 p)
    {
        Vector2 c = ((p - _grid.ChildMargins / 2) / Step).Floor();
        return new Cell(Math.Max(0, (int)c.Y), Math.Max(0, (int)c.X));
    }

    /// <summary>Once per frame: follows the tab that is shown, the size of the window and what the tab holds.</summary>
    public void Tick(bool enabled)
    {
        var tab = s_inventory!.GetValue(_grid) as BankTabInventory;
        bool free = enabled && tab != null;
        if (free != _free) Switch(free);
        if (!free || !_scroll.IsInsideTree() || !_scroll.IsVisibleInTree()) return;
        if (tab != _tab) { _tab = tab; _drawnVersion = -1; }
        _layout = _layouts.Of(_tab!, FittingCols);
        Fit();
        if (_grid.GetViewport().GuiIsDragging()) ScrollAtEdges(); else SetHover(null);
        if (_drawnVersion != _layouts.Version) { _drawnVersion = _layouts.Version; _grid.QueueRedraw(); }
    }

    void Switch(bool free)
    {
        _free = free;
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
                if (_grid.Query == null) b.CanDrag = b.CanDrop = s_inventory!.GetValue(_grid) is StackableInventory { IsConfigurationLocked: false };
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
        _rows = Math.Max(_layout.Rows + SpareRows, (int)((_scroll.Size.Y - _grid.ChildMargins.Y) / Step.Y));
        Modes(ScrollContainer.ScrollMode.ShowAlways, cols > fitting ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.ShowNever);
        var bar = (Control)s_ownScroll!.GetValue(_grid)!;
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
        if (!_free || _layout == null || !_scroll.IsInsideTree() || !_scroll.IsVisibleInTree()) return;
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

    // ---------------------------------------------------------------- moving items

    bool IsOurs(Variant data) => !Fixed && data.VariantType == Variant.Type.Object && data.AsGodotObject() is DragData d && d.Group == _grid.StackDragGroup;

    bool CanDrop(Vector2 at, Variant data)
    {
        if (!_free || _layout == null || !IsOurs(data)) return false;
        Cell cell = CellAt(at);
        bool ok = cell.Row < _rows && cell.Col < Math.Max(FittingCols, _layout.Cols) && _layout.At(cell) == null;
        SetHover(ok ? cell : null);
        return ok;
    }

    void Drop(Vector2 at, Variant data)
    {
        if (CanDrop(at, data) && data.AsGodotObject() is DragData d) MoveTo(d.Index, CellAt(at));
        SetHover(null);
    }

    void DroppedOnItem(object? sender, DragEventArgs e)
    {
        if (_free && _layout != null && !Fixed && e.FromGroup == _grid.StackDragGroup && sender is ItemStackButton { Stack: { } on } && _layout.Cells.TryGetValue(on.Item.Id, out Cell cell))
            MoveTo(e.From, cell);
    }

    /// <summary>The item dragged goes to the spot, or everything selected when it is one of several selected items.</summary>
    void MoveTo(int from, Cell to)
    {
        if (_tab == null || from < 0 || from >= _tab.Stacks.Count) return;
        List<string> items = _tab.IsStackAtIndexSelected(from) && _tab.SelectedStackCount > 1
            ? _tab.Stacks.Where(s => s.IsSelected).Select(s => s.Item.Id).ToList()
            : new List<string> { _tab.Stacks[from].Item.Id };
        _layouts.Move(_tab, items, to, FittingCols);
    }

    void ScrollAtEdges()
    {
        Vector2 mouse = _scroll.GetLocalMousePosition();
        if (mouse.X < 0 || mouse.X > _scroll.Size.X) return;
        if (mouse.Y < EdgeScroll && mouse.Y > -EdgeScroll) _scroll.ScrollVertical -= 10;
        else if (mouse.Y > _scroll.Size.Y - EdgeScroll && mouse.Y < _scroll.Size.Y + EdgeScroll) _scroll.ScrollVertical += 10;
    }

    void SetHover(Cell? cell)
    {
        if (_hover == cell) return;
        _hover = cell;
        _grid.QueueRedraw();
    }

    // ---------------------------------------------------------------- empty and kept spots

    static readonly StyleBoxFlat s_empty = Box(new Color(1, 1, 1, 0.025f), new Color(1, 1, 1, 0.07f));
    static readonly StyleBoxFlat s_target = Box(new Color(1, 1, 1, 0.12f), new Color(1, 1, 1, 0.45f));

    static StyleBoxFlat Box(Color fill, Color border)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(4);
        return box;
    }

    void DrawSpots()
    {
        if (!_free || _layout == null) return;
        int cols = Math.Max(FittingCols, _layout.Cols);
        HashSet<string> here = _tab!.Stacks.Select(s => s.Item.Id).ToHashSet();
        for (int r = 0; r < _rows; r++)
            for (int c = 0; c < cols; c++)
            {
                var cell = new Cell(r, c);
                var rect = new Rect2(PositionOf(cell), _grid.ChildSize);
                string? item = _layout.At(cell);
                if (item != null && here.Contains(item)) continue;
                _grid.DrawStyleBox(_hover == cell ? s_target : s_empty, rect);
                if (item == null || _layouts.Kept(item) is not { } kept) continue;
                Vector2 size = _grid.ChildSize * 0.7f;
                if (kept.Icon is { } icon) _grid.DrawTextureRect(icon, new Rect2(rect.Position + (rect.Size - size) / 2, size), false, new Color(1, 1, 1, 0.25f));
                if (s_lockedIcon?.GetValue(_grid) is Texture2D key) _grid.DrawTextureRect(key, new Rect2(rect.Position + new Vector2(rect.Size.X - 18, 2), new Vector2(16, 16)), false, new Color(1, 1, 1, 0.5f));
            }
    }

    /// <summary>A spot kept for a locked item that ran out: named by its tooltip, given up with a right-click.</summary>
    void Input(InputEvent e)
    {
        if (!_free || _layout == null || e is not InputEventMouse mouse) return;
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
            _grid.TooltipText = "";
            _grid.AcceptEvent();
        }
    }
}

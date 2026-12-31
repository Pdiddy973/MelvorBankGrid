using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.DataStructures;
using GamesByMalcs.Melvor2.Entities.Bank;

namespace BankGrid;

/// <summary>What makes the game sort a tab: one of its Sort buttons, or its auto-sort.</summary>
public enum SortKind { Manual, Auto }

/// <summary>
/// The layouts of one character's bank tabs, kept in layouts/(save).json next to the DLL. Nothing is added to the
/// save. The game's own order of a tab is kept the same as the reading order of the grid, so selecting a range works
/// as it looks and the bank keeps its order without this mod.
/// </summary>
public sealed class Layouts
{
    static readonly PropertyInfo? s_locked = typeof(BankInventoryComponent).GetProperty("LockedItems", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    /// <summary>True when the locked items can be read: without them, the spots kept for them would be given up.</summary>
    public static bool Supported => s_locked?.PropertyType == typeof(HashSet<Item>);
    static readonly PropertyInfo? s_moving = typeof(BankInventoryComponent).GetProperty("IsMovingItems", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    static readonly MethodInfo? s_customOrder = typeof(BankInventoryComponent).GetMethod("UpdateCustomSortOrder", BindingFlags.Instance | BindingFlags.NonPublic);

    readonly BankInventoryComponent _bank;
    readonly string _file;
    readonly Action<string> _log;
    readonly Dictionary<BankTabInventory, TabLayout> _tabs = new();
    /// <summary>The tabs that each kind of sort leaves alone.</summary>
    readonly Dictionary<SortKind, HashSet<BankTabInventory>> _off = new() { [SortKind.Manual] = new(), [SortKind.Auto] = new() };
    /// <summary>The tabs in the order the file has them.</summary>
    List<BankTabInventory> _order;
    List<string> _labels;
    /// <summary>What the file has now.</summary>
    Contents _written;
    /// <summary>Tabs with a layout or choices that this save does not have (an older one), or that were deleted: they stay in the file, for a save that has them.</summary>
    readonly List<AbsentTab> _absent = new();
    const int MaxAbsent = 10;
    sealed record AbsentTab(SavedTab Tab, bool Free, bool NoManualSort, bool NoAutoSort, List<string>? Order);
    /// <summary>The tabs with a free grid. In the others the game's own order counts.</summary>
    readonly HashSet<BankTabInventory> _free = new();
    /// <summary>The order of the items in the tabs without a free grid, to go back to after a sort that is off there.</summary>
    readonly Dictionary<BankTabInventory, List<string>> _orders = new();
    /// <summary>What happened to a tab since it was last brought in line: a change, a sort that counts, one to undo.</summary>
    readonly HashSet<BankTabInventory> _changed = new(), _sorted = new(), _undo = new();
    /// <summary>The update in which a tab last got an item: the game's auto-sort comes right after that.</summary>
    readonly Dictionary<BankTabInventory, int> _gotItem = new();
    int _updates;

    /// <summary>True after something the player did: that is saved at once, as the game may be closed right after.</summary>
    public bool SaveNow { get; private set; }
    readonly object _gate = new();
    /// <summary>True when the numbers in _written are those of _order.</summary>
    bool _writtenOrder;
    bool _sorting, _unsaved, _added, _saveFailed;

    /// <summary>What a tab is known by: the game has no id for it, and its number is another one in an older save.</summary>
    sealed class SavedTab
    {
        public string? Label { get; set; }
        public List<string>? Items { get; set; }
        /// <summary>Only for a tab the save does not have: its spots, as its items may be in another tab now.</summary>
        public Dictionary<string, int[]>? Spots { get; set; }
    }

    /// <summary>
    /// The file: what each tab is known by, item id to tab number, row and column, the numbers of the tabs with a free grid and of those each kind of
    /// sort leaves alone, and the order of the tabs that only have no auto-sort (it also runs before this mod looks).
    /// </summary>
    sealed class Contents
    {
        public List<SavedTab>? Tabs { get; set; }
        public Dictionary<string, int[]> Items { get; set; } = new();
        public List<int> FreeGrid { get; set; } = new();
        public Dictionary<int, List<string>> Orders { get; set; } = new();
        public List<int> NoManualSort { get; set; } = new();
        public List<int> NoAutoSort { get; set; } = new();
        public List<int> Off(SortKind kind) => kind == SortKind.Auto ? NoAutoSort : NoManualSort;
    }

    /// <summary>Goes up with every change to a layout.</summary>
    public int Version { get; private set; }

    /// <summary>Throws an IOException or UnauthorizedAccessException when the file is there but cannot be read now.</summary>
    public Layouts(BankInventoryComponent bank, string file, Action<string> log)
    {
        _log = log;
        _bank = bank;
        _file = file;
        _order = bank.InventoryTabs.ToList();
        _labels = Labels(_order);
        Contents contents = _written = Read();
        // (by their number in the file; null: a tab this save does not have)
        BankTabInventory?[] known = Recognize(contents.Tabs, _order);
        for (int i = 0; i < known.Length && contents.Tabs != null; i++)
            // (also when the tab is still empty in this save: its spots would be given up)
            if (known[i] == null || known[i]!.Stacks.Count == 0 && contents.Tabs[i]?.Items is { Count: > 0 }) KeepAbsent(contents, i);
        // (the numbers in the file count from the start, for a tab deleted before the first save)
        _writtenOrder = contents.Tabs != null && known.SequenceEqual(_order) && _absent.Count == 0;
        if (!_writtenOrder) _unsaved = true;
        foreach (int number in contents.FreeGrid ?? new())
            if (known.ElementAtOrDefault(number) is { } tab) _free.Add(tab);
        foreach (BankTabInventory tab in _order) Track(tab, _free.Contains(tab) ? FromFile(contents, Array.IndexOf(known, tab), tab) : new TabLayout());
        foreach (var (kind, tabs) in _off)
            foreach (int number in contents.Off(kind) ?? new())
                if (known.ElementAtOrDefault(number) is { } tab) tabs.Add(tab);
        if (!bank.AutoSort) return;
        foreach (var (number, order) in contents.Orders ?? new())
            if (order != null && known.ElementAtOrDefault(number) is { } tab && !_free.Contains(tab) && _off[SortKind.Auto].Contains(tab))
            {
                // (another order is the player's own, made without this mod, unless the game's sort made it)
                if (tab.Stacks.All(s => order.Contains(s.Item.Id)) && !IsSorted(tab)) continue;
                _orders[tab] = order;
                _undo.Add(tab);
            }
    }

    Contents Read()
    {
        if (!File.Exists(_file)) return new();
        try { return JsonSerializer.Deserialize<Contents>(File.ReadAllText(_file)) ?? new(); }
        catch (JsonException) { File.Move(_file, _file + ".bad", overwrite: true); return new(); }   // (starts from the bank's own order)
    }

    /// <summary>Keeps a tab of the file for a save that has it, when there is something to keep and to know it by.</summary>
    void KeepAbsent(Contents from, int number)
    {
        if (from.Tabs?.ElementAtOrDefault(number) is not { } tab || string.IsNullOrEmpty(tab.Label) && tab.Items is not { Count: > 0 }) return;
        bool free = Has(from.FreeGrid, number), noManual = Has(from.NoManualSort, number), noAuto = Has(from.NoAutoSort, number);
        if (!free && !noManual && !noAuto) return;
        tab = new SavedTab { Label = tab.Label, Items = tab.Items, Spots = free ? SpotsOf(from, number) : null };
        _absent.Add(new(tab, free, noManual, noAuto, from.Orders?.GetValueOrDefault(number)));
        if (_absent.Count > MaxAbsent) _absent.RemoveAt(0);
    }

    static Dictionary<string, int[]> SpotsOf(Contents contents, int number) => contents.Tabs?.ElementAtOrDefault(number)?.Spots
        ?? (contents.Items ?? new()).Where(i => i.Value is { Length: 3 } && i.Value[0] == number).ToDictionary(i => i.Key, i => i.Value);

    static bool Has(List<int>? numbers, int number) => numbers != null && numbers.Contains(number);

    /// <summary>True when the game's sort changes nothing. (A custom order is always "sorted", which says nothing.)</summary>
    bool IsSorted(BankTabInventory tab)
    {
        if (_bank.ItemSortingType == ItemSortingType.Custom) return false;
        List<string> before = tab.Stacks.Select(s => s.Item.Id).ToList();
        _sorting = true;
        try { _bank.SortItemsInTab(tab); }
        finally { _sorting = false; }
        if (before.SequenceEqual(tab.Stacks.Select(s => s.Item.Id))) return true;
        Dictionary<string, int> place = before.Select((item, i) => (item, i)).ToDictionary(p => p.item, p => p.i);
        Sort(tab, item => place[item]);
        return false;
    }

    static List<string> Labels(List<BankTabInventory> tabs) => tabs.Select(t => t.Label ?? "").ToList();

    /// <summary>
    /// Finds the tabs of the file in the bank, by their name and items: after an older save is loaded they may be in
    /// another order, or not all be there. The most alike go first, and the same number decides between equals.
    /// </summary>
    static BankTabInventory?[] Recognize(List<SavedTab>? saved, List<BankTabInventory> now)
    {
        if (saved == null) return now.ToArray();   // (a file from before tabs were described)
        var found = new BankTabInventory?[saved.Count];
        List<HashSet<string>> then = saved.Select(t => (t?.Items ?? new()).ToHashSet()).ToList(), here = now.Select(t => t.Stacks.Select(s => s.Item.Id).ToHashSet()).ToList();
        var pairs = new List<(int Then, int Now, double Alike)>();
        for (int i = 0; i < saved.Count; i++)
            for (int j = 0; j < now.Count; j++)
            {
                int both = then[i].Count(here[j].Contains);
                bool named = !string.IsNullOrEmpty(now[j].Label) && saved[i]?.Label == now[j].Label;
                // (a few items in common only say something about a tab in the same place, without another name)
                bool same = i == j && (string.IsNullOrEmpty(now[j].Label) || string.IsNullOrEmpty(saved[i]?.Label));
                if (!named && (both == 0 || !same && both * 2 < Math.Min(then[i].Count, here[j].Count))) continue;
                pairs.Add((i, j, (named ? 1 : 0) + both / (double)Math.Max(1, then[i].Count + here[j].Count - both)));
            }
        foreach (var (i, j, _) in pairs.OrderByDescending(p => p.Alike).ThenBy(p => p.Then == p.Now ? 0 : 1))
            if (found[i] == null && !found.Contains(now[j])) found[i] = now[j];
        // (nothing to know an empty tab by but its place, unless it has another name)
        for (int i = 0; i < Math.Min(saved.Count, now.Count); i++)
            if (found[i] == null && !found.Contains(now[i]) && (then[i].Count == 0 || here[i].Count == 0)
                && (string.IsNullOrEmpty(saved[i]?.Label) || string.IsNullOrEmpty(now[i].Label))) found[i] = now[i];
        return found;
    }

    TabLayout Track(BankTabInventory tab, TabLayout layout)
    {
        _tabs[tab] = layout;
        tab.StacksChanged += StacksChanged;
        lock (_gate) _changed.Add(tab);
        return layout;
    }

    HashSet<Item> Locked => s_locked?.GetValue(_bank) as HashSet<Item> ?? new();

    public HashSet<string> LockedIds() => Locked.Select(i => i.Id).ToHashSet();

    /// <summary>The locked item with this id (null: it is not locked).</summary>
    public Item? Kept(string id) => Locked.FirstOrDefault(i => i.Id == id);

    public bool IsHere(BankTabInventory tab, string id) => Kept(id) is { } item ? tab.GetStackCount(item) > 0 : tab.Stacks.Any(s => s.Item.Id == id);

    /// <summary>
    /// Brings every tab in line, also the ones that are not open: a sort of all tabs reaches them too. Without a number
    /// of columns (the bank was not shown yet) the ones with a free grid wait.
    /// </summary>
    public void Update(int cols)
    {
        lock (_gate) _updates++;
        foreach (BankTabInventory tab in _bank.InventoryTabs)
            if (!IsFree(tab)) FollowGame(tab);
            else if (cols > 0) Of(tab, cols);
    }

    public bool IsFree(BankTabInventory tab) => _free.Contains(tab);

    /// <summary>
    /// Gives a tab a free grid, which starts from the order it has, or takes it away: its spots are forgotten and the tab
    /// is left to the game, sorted when its auto-sort is on.
    /// </summary>
    public void SetFree(BankTabInventory tab, bool free)
    {
        if (!(free ? _free.Add(tab) : _free.Remove(tab))) return;
        if (_tabs.TryGetValue(tab, out TabLayout? layout)) layout.Clear();
        _orders.Remove(tab);
        lock (_gate)
        {
            _sorted.Remove(tab);
            _undo.Remove(tab);
            _changed.Add(tab);
        }
        Changed();
        SaveNow = true;
        if (!free && _bank.AutoSort && !IsOff(SortKind.Auto, tab)) _bank.SortItemsInTab(tab);
    }

    /// <summary>A tab without a free grid: remembers its order, or puts it back after a sort that is off there.</summary>
    void FollowGame(BankTabInventory tab)
    {
        if (!_tabs.ContainsKey(tab)) Track(tab, new TabLayout());
        bool sorted, undo;
        lock (_gate)
        {
            sorted = _sorted.Remove(tab);
            undo = _undo.Remove(tab);
            if (!_changed.Remove(tab) && !sorted && !undo) return;
        }
        if (undo && !sorted && _orders.TryGetValue(tab, out List<string>? order))
        {
            // (new items stay at the end)
            var place = new Dictionary<string, int>();
            foreach (string item in order) place.TryAdd(item, place.Count);
            Sort(tab, item => place.GetValueOrDefault(item, int.MaxValue));
        }
        List<string> now = tab.Stacks.Select(s => s.Item.Id).ToList();
        if (_orders.TryGetValue(tab, out List<string>? before) && before.SequenceEqual(now)) return;
        _orders[tab] = now;
        _unsaved = true;
        if (IsOff(SortKind.Auto, tab)) SaveNow = true;
    }

    void Sort<T>(BankTabInventory tab, Func<string, T> place) where T : IComparable<T>
    {
        _sorting = true;
        try { tab.SortItems(Comparer<ItemStack>.Create((a, b) => place(a.Item.Id).CompareTo(place(b.Item.Id)))); }
        finally { _sorting = false; }
    }

    /// <summary>The layout of a tab, brought in line with what the tab holds and with the game's Sort.</summary>
    public TabLayout Of(BankTabInventory tab, int cols)
    {
        if (!_tabs.TryGetValue(tab, out TabLayout? layout)) layout = Track(tab, new TabLayout());
        bool changed, sorted;
        lock (_gate)
        {
            // (an item that came into one tab may have a spot kept in another)
            if (_added) { _added = false; _changed.UnionWith(_tabs.Keys); }
            changed = _changed.Remove(tab) | _undo.Remove(tab);   // (the grid keeps its spots, KeepOrder does the rest)
            sorted = _sorted.Remove(tab);
        }
        if (!changed && !sorted) return layout;
        List<string> present = tab.Stacks.Select(s => s.Item.Id).ToList();
        HashSet<string> locked = Locked.Select(i => i.Id).ToHashSet();
        bool moved = layout.Sync(present, id => locked.Contains(id) && !IsElsewhere(tab, id), cols);
        if (sorted) { layout.Pack(present, locked.Contains, cols); moved = true; }
        if (moved) Changed();
        KeepOrder(tab, layout);
        return layout;
    }

    /// <summary>True when the item is in another tab, or went to another one before it ran out.</summary>
    bool IsElsewhere(BankTabInventory tab, string id)
    {
        if (Kept(id) is not { } item) return false;
        if (_bank.TryGetTabForItem(item, out BankTabInventory? other) && other != null) return other != tab;
        // (where the game will put it when it comes back: a tab with a matching tag goes first)
        BankTabInventory? home = _bank.InventoryTabs.FirstOrDefault(t => t.AssociatedTagMatches(item)) ?? _bank.DefaultItemTabs.GetValueOrDefault(item);
        return home != null && home != tab;
    }

    /// <summary>The spots the file has for a tab, and for items that came into it since (when those are free).</summary>
    static TabLayout FromFile(Contents contents, int number, BankTabInventory tab)
    {
        var layout = new TabLayout();
        HashSet<string> here = tab.Stacks.Select(s => s.Item.Id).ToHashSet();
        Dictionary<string, int[]> own = SpotsOf(contents, number);
        foreach (var (item, spot) in own.Concat((contents.Items ?? new()).Where(i => here.Contains(i.Key) && !own.ContainsKey(i.Key))))
            if (spot is { Length: 3 }) layout.Set(item, new Cell(spot[1], spot[2]));
        return layout;
    }

    /// <summary>True when this kind of sort leaves the tab alone.</summary>
    public bool IsOff(SortKind kind, BankTabInventory tab)
    {
        lock (_gate) return _off[kind].Contains(tab);
    }

    public void SetOff(SortKind kind, BankTabInventory tab, bool off)
    {
        lock (_gate) if (off ? _off[kind].Add(tab) : _off[kind].Remove(tab)) _unsaved = SaveNow = true;
    }

    /// <summary>
    /// May come from the game's own thread: only noted here. The game's auto-sort sorts a tab right after it got an item;
    /// SortPressed tells about the Sort buttons. Any other sort counts (several items dragged in the game's own grid come
    /// as one too).
    /// </summary>
    void StacksChanged(object? sender, CollectionChangedEventArgs<IReadonlyItemStack> e)
    {
        if (_sorting || sender is not BankTabInventory tab) return;
        bool autoSort = _bank.AutoSort;
        lock (_gate)
        {
            // (also raised, without new items, when a stack only grows: the game does not sort then)
            if (e.Action == CollectionChangedAction.Add && e.NewItems is { Count: > 0 })
            {
                _added = true;
                // (an item moved from another tab is not sorted in; the sort after an import of a bank setup counts)
                if (s_moving?.GetValue(_bank) is true) _gotItem.Remove(tab); else _gotItem[tab] = _updates;
            }
            if (e.Action != CollectionChangedAction.Sort) { _changed.Add(tab); return; }
            bool automatic = autoSort && _gotItem.TryGetValue(tab, out int update) && _updates - update <= 1;
            (automatic && _off[SortKind.Auto].Contains(tab) ? _undo : _sorted).Add(tab);
        }
    }

    /// <summary>Right after a Sort button sorted these tabs, before the grid follows.</summary>
    public void SortPressed(IEnumerable<BankTabInventory> tabs)
    {
        lock (_gate)
            foreach (BankTabInventory tab in tabs.Where(_tabs.ContainsKey))
            {
                bool off = _off[SortKind.Manual].Contains(tab);
                (off ? _sorted : _undo).Remove(tab);
                (off ? _undo : _sorted).Add(tab);
            }
    }

    /// <summary>Moves items to a spot; a group keeps its shape around the first item, within <paramref name="width"/> columns (the grid's width, default cols).</summary>
    public void Move(BankTabInventory tab, IReadOnlyList<string> items, Cell to, int cols, int? width = null)
    {
        TabLayout layout = Of(tab, cols);
        HashSet<string> locked = Locked.Select(i => i.Id).ToHashSet();
        if (items.Count == 1 ? !layout.Move(items[0], to, locked.Contains) : !layout.MoveGroup(items, to, locked.Contains, width ?? cols)) return;
        Changed();
        SaveNow = true;
        KeepOrder(tab, layout);
        if (_bank.ItemSortingType == ItemSortingType.Custom) s_customOrder?.Invoke(_bank, null);
    }

    public void Free(BankTabInventory tab, string item)
    {
        if (_tabs.TryGetValue(tab, out TabLayout? layout) && layout.Remove(item)) { Changed(); SaveNow = true; }
    }

    void Changed()
    {
        Version++;
        _unsaved = true;
    }

    /// <summary>Puts the game's order of the tab in the reading order of the grid, when it is not.</summary>
    void KeepOrder(BankTabInventory tab, TabLayout layout)
    {
        for (int i = 1; i < tab.Stacks.Count; i++)
        {
            if (layout.Cells[tab.Stacks[i - 1].Item.Id].CompareTo(layout.Cells[tab.Stacks[i].Item.Id]) <= 0) continue;
            Sort(tab, item => layout.Cells[item]);
            return;
        }
    }

    /// <summary>Writes the file when something changed.</summary>
    public void Save()
    {
        SaveNow = false;
        List<BankTabInventory> order = _bank.InventoryTabs.ToList();
        List<string> labels = Labels(order);
        if (!_unsaved && _order.SequenceEqual(order) && _labels.SequenceEqual(labels)) return;
        for (int i = 0; i < _order.Count; i++)
            if (_writtenOrder && !order.Contains(_order[i])) KeepAbsent(_written, i);
        _order = order;
        _labels = labels;
        var all = new Contents { Tabs = order.Select((t, i) => new SavedTab { Label = labels[i], Items = t.Stacks.Select(s => s.Item.Id).ToList() }).ToList() };
        for (int i = 0; i < _order.Count; i++)
        {
            if (_free.Contains(_order[i])) all.FreeGrid.Add(i);
            else if (IsOff(SortKind.Auto, _order[i]) && _orders.TryGetValue(_order[i], out List<string>? items)) all.Orders[i] = items;
            foreach (SortKind kind in _off.Keys) if (IsOff(kind, _order[i])) all.Off(kind).Add(i);
            if (!_free.Contains(_order[i]) || !_tabs.TryGetValue(_order[i], out TabLayout? layout)) continue;
            foreach (var (item, c) in layout.Cells) all.Items[item] = new[] { i, c.Row, c.Col };
        }
        foreach (AbsentTab absent in _absent)
        {
            int i = all.Tabs.Count;
            all.Tabs.Add(absent.Tab);
            if (absent.Free) all.FreeGrid.Add(i);
            if (absent.NoManualSort) all.NoManualSort.Add(i);
            if (absent.NoAutoSort) all.NoAutoSort.Add(i);
            if (absent.Order != null) all.Orders[i] = absent.Order;
        }
        _written = all;
        _writtenOrder = true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".new", JsonSerializer.Serialize(all));
            File.Move(_file + ".new", _file, overwrite: true);
            _unsaved = _saveFailed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)   // (another program has it: again later)
        {
            _unsaved = true;
            if (!_saveFailed) _log("The layout could not be saved, trying again: " + e.Message);
            _saveFailed = true;
        }
    }

    public void Close()
    {
        foreach (BankTabInventory tab in _tabs.Keys) tab.StacksChanged -= StacksChanged;
        Save();
        if (_unsaved) _log("The layout could not be saved when the save was closed: the last changes to it are lost.");
    }
}

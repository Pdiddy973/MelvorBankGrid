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

/// <summary>
/// The layouts of one character's bank tabs, kept in layouts/(save).json next to the DLL. Nothing is added to the
/// save. The game's own order of a tab is kept the same as the reading order of the grid, so selecting a range works
/// as it looks and the bank keeps its order without this mod.
/// </summary>
public sealed class Layouts
{
    static readonly PropertyInfo? s_locked = typeof(BankInventoryComponent).GetProperty("LockedItems", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    static readonly MethodInfo? s_customOrder = typeof(BankInventoryComponent).GetMethod("UpdateCustomSortOrder", BindingFlags.Instance | BindingFlags.NonPublic);

    readonly BankInventoryComponent _bank;
    readonly string _file;
    readonly Dictionary<BankTabInventory, TabLayout> _tabs = new();
    /// <summary>What the file says, for tabs and items not seen yet: item id to tab number, row and column.</summary>
    readonly Dictionary<string, int[]> _saved = new();
    readonly HashSet<BankTabInventory> _changed = new(), _sorted = new();
    readonly object _gate = new();
    bool _sorting, _unsaved;

    /// <summary>Goes up with every change to a layout.</summary>
    public int Version { get; private set; }

    public Layouts(BankInventoryComponent bank, string file)
    {
        _bank = bank;
        _file = file;
        if (!File.Exists(file)) return;
        try
        {
            foreach (var (item, spot) in JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllText(file)) ?? new())
                if (spot is { Length: 3 }) _saved[item] = spot;
        }
        catch (JsonException) { File.Move(file, file + ".bad", overwrite: true); }   // (starts from the bank's own order)
    }

    HashSet<Item> Locked => s_locked?.GetValue(_bank) as HashSet<Item> ?? new();

    /// <summary>The locked item with this id (null: it is not locked).</summary>
    public Item? Kept(string id) => Locked.FirstOrDefault(i => i.Id == id);

    public bool IsHere(BankTabInventory tab, string id) => Kept(id) is { } item ? tab.GetStackCount(item) > 0 : tab.Stacks.Any(s => s.Item.Id == id);

    /// <summary>The layout of a tab, brought in line with what the tab holds and with the game's Sort.</summary>
    public TabLayout Of(BankTabInventory tab, int cols)
    {
        bool isNew = !_tabs.TryGetValue(tab, out TabLayout? layout);
        if (isNew)
        {
            _tabs[tab] = layout = FromFile(tab);
            tab.StacksChanged += StacksChanged;
        }
        bool changed, sorted;
        lock (_gate) { changed = _changed.Remove(tab); sorted = _sorted.Remove(tab); }
        if (!isNew && !changed && !sorted) return layout!;
        List<string> present = tab.Stacks.Select(s => s.Item.Id).ToList();
        HashSet<string> locked = Locked.Select(i => i.Id).ToHashSet();
        bool moved = layout!.Sync(present, id => locked.Contains(id) && !IsElsewhere(tab, id), cols);
        if (sorted) { layout.Pack(present, locked.Contains, cols); moved = true; }
        if (moved) Changed();
        KeepOrder(tab, layout);
        return layout;
    }

    bool IsElsewhere(BankTabInventory tab, string id) => Kept(id) is { } item && _bank.TryGetTabForItem(item, out BankTabInventory? other) && other != null && other != tab;

    TabLayout FromFile(BankTabInventory tab)
    {
        var layout = new TabLayout();
        int number = _bank.InventoryTabs.IndexOf(tab);
        HashSet<string> here = tab.Stacks.Select(s => s.Item.Id).ToHashSet();
        foreach (var (item, spot) in _saved)
            if (here.Contains(item) || spot[0] == number) layout.Set(item, new Cell(spot[1], spot[2]));
        return layout;
    }

    /// <summary>May come from the game's own thread: only noted here.</summary>
    void StacksChanged(object? sender, CollectionChangedEventArgs<IReadonlyItemStack> e)
    {
        if (_sorting || sender is not BankTabInventory tab) return;
        lock (_gate) (e.Action == CollectionChangedAction.Sort ? _sorted : _changed).Add(tab);
    }

    public void Move(BankTabInventory tab, IReadOnlyList<string> items, Cell to, int cols)
    {
        TabLayout layout = Of(tab, cols);
        HashSet<string> locked = Locked.Select(i => i.Id).ToHashSet();
        if (items.Count == 1 ? !layout.Move(items[0], to, locked.Contains) : !layout.MoveGroup(items, to, locked.Contains, cols)) return;
        Changed();
        KeepOrder(tab, layout);
        if (_bank.ItemSortingType == ItemSortingType.Custom) s_customOrder?.Invoke(_bank, null);
    }

    public void Free(BankTabInventory tab, string item)
    {
        if (_tabs.TryGetValue(tab, out TabLayout? layout) && layout.Remove(item)) Changed();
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
            _sorting = true;
            try { tab.SortItems(Comparer<ItemStack>.Create((a, b) => layout.Cells[a.Item.Id].CompareTo(layout.Cells[b.Item.Id]))); }
            finally { _sorting = false; }
            return;
        }
    }

    /// <summary>Writes the file when something changed.</summary>
    public void Save()
    {
        if (!_unsaved) return;
        _unsaved = false;
        var all = new Dictionary<string, int[]>();
        for (int i = 0; i < _bank.InventoryTabs.Count; i++)
            if (_tabs.TryGetValue(_bank.InventoryTabs[i], out TabLayout? layout))
                foreach (var (item, c) in layout.Cells) all[item] = new[] { i, c.Row, c.Col };
            else
                foreach (var (item, spot) in _saved) if (spot[0] == i) all.TryAdd(item, spot);
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file + ".new", JsonSerializer.Serialize(all));
        File.Move(_file + ".new", _file, overwrite: true);
    }

    public void Close()
    {
        foreach (BankTabInventory tab in _tabs.Keys) tab.StacksChanged -= StacksChanged;
        Save();
    }
}

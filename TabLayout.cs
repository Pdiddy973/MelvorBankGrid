using System;
using System.Collections.Generic;
using System.Linq;

namespace BankGrid;

/// <summary>A spot in a bank tab.</summary>
public readonly record struct Cell(int Row, int Col) : IComparable<Cell>
{
    /// <summary>Reading order: row by row, left to right.</summary>
    public int CompareTo(Cell other) => Row != other.Row ? Row.CompareTo(other.Row) : Col.CompareTo(other.Col);
}

/// <summary>Which spot each item of one bank tab has. Items are known by their id; no two share a spot.</summary>
public sealed class TabLayout
{
    readonly Dictionary<string, Cell> _cells = new();
    readonly Dictionary<Cell, string> _items = new();

    public IReadOnlyDictionary<string, Cell> Cells => _cells;
    public int Rows => _items.Count == 0 ? 0 : _items.Keys.Max(c => c.Row) + 1;
    public int Cols => _items.Count == 0 ? 0 : _items.Keys.Max(c => c.Col) + 1;
    public string? At(Cell cell) => _items.GetValueOrDefault(cell);

    /// <summary>Gives an item a spot. False when another item has it.</summary>
    public bool Set(string item, Cell cell)
    {
        if (cell.Row < 0 || cell.Col < 0 || _items.TryGetValue(cell, out string? other) && other != item) return false;
        Remove(item);
        _cells[item] = cell;
        _items[cell] = item;
        return true;
    }

    public bool Remove(string item)
    {
        if (!_cells.Remove(item, out Cell cell)) return false;
        _items.Remove(cell);
        return true;
    }

    public void Clear()
    {
        _cells.Clear();
        _items.Clear();
    }

    /// <summary>The first free spot from this one on, in reading order, in a grid this many columns wide.</summary>
    public Cell FirstFree(int cols, Cell from = default)
    {
        cols = Math.Max(1, cols);
        Cell c = from.Col >= cols ? new Cell(from.Row + 1, 0) : from;
        while (_items.ContainsKey(c)) c = c.Col + 1 < cols ? c with { Col = c.Col + 1 } : new Cell(c.Row + 1, 0);
        return c;
    }

    /// <summary>
    /// Brings the layout in line with the items the tab holds: new ones get the first free spot, ones that are gone lose
    /// theirs unless it is kept for them. True when anything changed.
    /// </summary>
    public bool Sync(IReadOnlyList<string> present, Func<string, bool> keepWhenGone, int cols)
    {
        var here = new HashSet<string>(present);
        bool changed = false;
        foreach (string gone in _cells.Keys.Where(i => !here.Contains(i) && !keepWhenGone(i)).ToList()) changed |= Remove(gone);
        Cell next = default;
        foreach (string item in present)
        {
            if (_cells.ContainsKey(item)) continue;
            next = FirstFree(cols, next);
            changed |= Set(item, next);
        }
        return changed;
    }

    /// <summary>Lines the items up in this order without gaps, around the ones that stay where they are.</summary>
    public void Pack(IReadOnlyList<string> order, Func<string, bool> stays, int cols)
    {
        List<string> moving = order.Where(i => !stays(i)).ToList();
        foreach (string item in moving) Remove(item);
        Cell next = default;
        foreach (string item in moving) Set(item, next = FirstFree(cols, next));
    }

    /// <summary>Moves an item to a spot; an item that is there goes to the spot it came from. False when either one stays.</summary>
    public bool Move(string item, Cell to, Func<string, bool> stays)
    {
        if (!_cells.TryGetValue(item, out Cell from) || from == to || to.Row < 0 || to.Col < 0 || stays(item)) return false;
        string? other = At(to);
        if (other != null && stays(other)) return false;
        Remove(item);
        if (other != null) { Remove(other); Set(other, from); }
        return Set(item, to);
    }

    /// <summary>Moves several items: the first to this spot (or the next free one), the rest to the free ones after it.</summary>
    public bool MoveGroup(IReadOnlyList<string> items, Cell to, Func<string, bool> stays, int cols)
    {
        List<string> moving = items.Where(i => _cells.ContainsKey(i) && !stays(i)).ToList();
        if (moving.Count == 0) return false;
        List<Cell> spots = GroupSpots(moving, to, stays, cols);
        foreach (string item in moving) Remove(item);
        for (int i = 0; i < moving.Count; i++) Set(moving[i], spots[i]);
        return true;
    }

    /// <summary>Where MoveGroup would put each item that moves, in order, without moving anything (to show it while dragging).</summary>
    public List<Cell> GroupSpots(IReadOnlyList<string> items, Cell to, Func<string, bool> stays, int cols)
    {
        List<string> moving = items.Where(i => _cells.ContainsKey(i) && !stays(i)).ToList();
        HashSet<string> leaving = moving.ToHashSet();
        var taken = _items.Where(p => !leaving.Contains(p.Value)).Select(p => p.Key).ToHashSet();
        cols = Math.Max(1, cols);
        var spots = new List<Cell>(moving.Count);
        foreach (string _ in moving)
        {
            Cell c = to.Col >= cols ? new Cell(to.Row + 1, 0) : to;
            while (taken.Contains(c)) c = c.Col + 1 < cols ? c with { Col = c.Col + 1 } : new Cell(c.Row + 1, 0);
            taken.Add(c);
            spots.Add(to = c);
        }
        return spots;
    }
}

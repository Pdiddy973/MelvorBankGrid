using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Saves;
using Godot;
using MelvorModLoader;

namespace BankGrid;

/// <summary>
/// Makes the bank a free grid: any item in any spot, with gaps. A locked item keeps its spot: it is not dragged, swapped
/// or sorted away, and the spot waits for it when it runs out. A "Free grid" tick box in the bank switches it on and off.
/// </summary>
public class BankGridMod : IMod
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly PropertyInfo? s_tabView = typeof(BankInventoryComponentView).GetProperty("TabView", Private);
    static readonly PropertyInfo? s_inventory = typeof(BankInventoryComponentView).GetProperty("Inventory", Private);
    static readonly PropertyInfo? s_sortAll = typeof(BankInventoryComponentView).GetProperty("SortAllButton", Private);
    static readonly PropertyInfo? s_saveId = typeof(SaveManager).GetProperty("ActiveSaveId", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);

    ModContext _ctx = null!;
    Settings _settings = new();
    string _settingsFile = "";
    int _frame;
    BankInventoryComponent? _bank;
    Layouts? _layouts;
    GridView? _view;
    CheckBox? _box;
    bool _broken;

    public sealed class Settings
    {
        public bool FreeGrid { get; set; } = true;
    }

    public void OnLoad(ModContext ctx)
    {
        _ctx = ctx;
        _settingsFile = Path.Combine(ctx.Directory, "settings.json");
        try { if (File.Exists(_settingsFile)) _settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_settingsFile)) ?? new Settings(); }
        catch (Exception e) { ctx.Log("settings.json could not be read, using the defaults: " + e.Message); }
        if (!GridView.Supported || s_tabView == null || s_inventory == null)
        {
            ctx.Log("This game version's bank is not the one this mod knows: the bank stays as it is.");
            return;
        }
        ctx.Frame += () => Guard(Tick);
        RenderingServer.FramePreDraw += () => { if (_bank != null && _view is { Alive: true } && !GameAccess.IsComputingOffline) Guard(_view.Place); };
    }

    /// <summary>An error switches the free grid off until the game is started again, so the bank stays usable.</summary>
    void Guard(Action work)
    {
        if (_broken) return;
        try { work(); }
        catch (Exception e)
        {
            _broken = true;
            _ctx.Log("The free grid was switched off after an error: " + e);
            try { if (_view is { Alive: true }) _view.Tick(false); } catch (Exception again) { _ctx.Log("The game's own grid could not be put back: " + again.Message); }
        }
    }

    void Tick()
    {
        _frame++;
        if (_frame % 60 == 0) _layouts?.Save();
        if (_frame % 15 == 0) Look();
        if (_bank != null && _view is { Alive: true }) _view.Tick(_settings.FreeGrid);
    }

    /// <summary>Finds the bank page that is open. The page may be made again, or show another character's bank.</summary>
    void Look()
    {
        if (GameAccess.CurrentGame is not { IsSaveLoaded: true }) { Open(null); return; }
        if (GameAccess.FindNode<BankInventoryComponentView>() is not { } page || s_inventory!.GetValue(page) is not BankInventoryComponent bank) return;
        if ((s_tabView!.GetValue(page) as StackableInventoryView)?.GridScroller is not { } grid) return;
        Open(bank);
        if (_view is not { Alive: true } || _view.Grid != grid) _view = new GridView(grid);
        _view.Layouts = _layouts!;
        AddBox(page);
    }

    void Open(BankInventoryComponent? bank)
    {
        if (ReferenceEquals(bank, _bank)) return;
        _layouts?.Close();
        _bank = bank;
        _layouts = bank == null ? null : new Layouts(bank, Path.Combine(_ctx.Directory, "layouts", SaveName() + ".json"));
    }

    static string SaveName()
    {
        string id = s_saveId?.GetValue(null)?.ToString() ?? "";
        return id == "" ? "save" : string.Concat(id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
    }

    /// <summary>The tick box, next to the bank's sort buttons.</summary>
    void AddBox(BankInventoryComponentView page)
    {
        if (_box != null && GodotObject.IsInstanceValid(_box)) return;
        if (s_sortAll?.GetValue(page) is not Button sort || sort.GetParent() is not Container row) return;
        _box = new CheckBox { Name = "BankGridBox", Text = Lang.T("Free grid"), ButtonPressed = _settings.FreeGrid,
            TooltipText = Lang.T("Any item in any spot. A locked item keeps its spot, also when you sort or run out of it.") };
        _box.Toggled += on =>
        {
            _settings.FreeGrid = on;
            try { File.WriteAllText(_settingsFile, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception e) { _ctx.Log("settings.json could not be written: " + e.Message); }
        };
        row.AddChild(_box);
        row.MoveChild(_box, sort.GetIndex() + 1);
    }
}

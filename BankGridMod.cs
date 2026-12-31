using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Saves;
using Godot;
using MelvorModLoader;

namespace BankGrid;

/// <summary>
/// Makes the bank a free grid: any item in any spot, with gaps. A locked item keeps its spot: it is not dragged, swapped
/// or sorted away, and the spot waits for it when it runs out. Tick boxes in the bank, for the tab that is open, switch
/// the free grid on and keep the game's Sort buttons and its auto-sort out of the tab, with or without the free grid.
/// </summary>
public class BankGridMod : IMod
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly PropertyInfo? s_tabView = typeof(BankInventoryComponentView).GetProperty("TabView", Private);
    static readonly PropertyInfo? s_inventory = typeof(BankInventoryComponentView).GetProperty("Inventory", Private);
    static readonly PropertyInfo? s_sortAll = typeof(BankInventoryComponentView).GetProperty("SortAllButton", Private);
    static readonly PropertyInfo? s_sortTab = typeof(BankInventoryComponentView).GetProperty("SortTabButton", Private);
    static readonly PropertyInfo? s_sortingOption = typeof(BankSettingsView).GetProperty("SortingOptionButton", Private);
    static readonly PropertyInfo? s_saveId = typeof(SaveManager).GetProperty("ActiveSaveId", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);

    ModContext _ctx = null!;
    Settings _settings = new();
    string _settingsFile = "";
    int _frame;
    BankInventoryComponent? _bank;
    Layouts? _layouts;
    GridView? _view;
    /// <summary>The free grid of every bank page that is still there: a page never gets a second one.</summary>
    readonly List<GridView> _views = new();
    /// <summary>The bank page the free grid was last put in.</summary>
    BankInventoryComponentView? _page;
    /// <summary>A bank page that just opened and has no free grid yet.</summary>
    BankInventoryComponentView? _newPage;
    CheckBox? _box;
    Control? _settingRow;
    OptionButton? _gridPick;
    CanvasLayer? _window;
    readonly Dictionary<SortKind, CheckBox> _sortBoxes = new();
    bool _broken, _readFailed;

    public sealed class Settings
    {
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public GridLines GridLines { get; set; } = GridLines.FreeTabs;
        /// <summary>The color of the grid, as #RRGGBB.</summary>
        public string GridColor { get; set; } = DefaultColor;
        /// <summary>In percent.</summary>
        public int GridBrightness { get; set; } = 100;
        /// <summary>Writes drag-debug.log, a trace of what the grid does while items are dragged. Only in the file when on.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool DebugLog { get; set; }
    }

    const string DefaultColor = "#FFFFFF";
    const int MinBrightness = 10, MaxBrightness = 200;

    public void OnLoad(ModContext ctx)
    {
        _ctx = ctx;
        _settingsFile = Path.Combine(ctx.Directory, "settings.json");
        try { if (File.Exists(_settingsFile)) _settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_settingsFile)) ?? new Settings(); }
        catch (Exception e) { ctx.Log("settings.json could not be read, using the defaults: " + e.Message); }
        _settings.GridColor = Ui.Hex(_settings.GridColor) ?? DefaultColor;
        _settings.GridBrightness = Math.Clamp(_settings.GridBrightness, MinBrightness, MaxBrightness);
        GridView.SetLook(Color.FromHtml(_settings.GridColor), _settings.GridBrightness);
        if (_settings.DebugLog) DragLog.Start(Path.Combine(ctx.Directory, "drag-debug.log"), ctx.Log);
        if (!GridView.Supported || !Layouts.Supported || s_tabView == null || s_inventory == null)
        {
            ctx.Log("This game version's bank is not the one this mod knows: the bank stays as it is.");
            return;
        }
        ctx.Frame += () => Guard(Tick);
        // (the game makes a new page each time the bank is opened: waiting for the next Look would show its own grid first)
        ctx.Tree.NodeAdded += node => { if (node is BankInventoryComponentView page) _newPage = page; };
        try { AddWindow(ctx); }
        catch (Exception e) when (e is MissingMethodException or TypeLoadException) { }   // (a loader older than 0.2.0 has no Mods menu)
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
            try { if (_view is { Alive: true }) _view.Tick(GridLines.Off, off: true); } catch (Exception again) { _ctx.Log("The game's own grid could not be put back: " + again.Message); }
        }
    }

    void Tick()
    {
        // (the loader does not run mods then, but the bank must not be touched while the game's own thread changes it)
        if (GameAccess.IsComputingOffline) return;
        _frame++;
        if (_frame % 60 == 0 || _layouts is { SaveNow: true }) _layouts?.Save();
        if (_newPage != null && (!GodotObject.IsInstanceValid(_newPage) || !_newPage.IsInsideTree())) _newPage = null;
        if (_frame % 15 == 0) Look();
        if (_newPage != null && _bank != null && ShowIn(_newPage)) _newPage = null;
        if (_frame % 30 == 0) DragLog.Flush();
        bool shown = _view is { Alive: true };
        _layouts?.Update(shown ? _view!.Cols : 0);
        if (_bank != null && shown) _view!.Tick(_settings.GridLines);
        ShowTabOptions();
    }

    /// <summary>The tick boxes show the choices of the tab that is open.</summary>
    void ShowTabOptions()
    {
        if (_bank == null || _layouts == null) return;
        BankTabInventory tab = _bank.SelectedTab;
        foreach (var (kind, box) in _sortBoxes)
        {
            if (!GodotObject.IsInstanceValid(box)) continue;
            bool off = _layouts.IsOff(kind, tab);
            Show(box, off, tab);
        }
        if (_box != null && GodotObject.IsInstanceValid(_box)) Show(_box, _layouts.IsFree(tab), tab);
    }

    static void Show(CheckBox box, bool on, BankTabInventory tab)
    {
        if (box.Disabled != tab.IsConfigurationLocked) box.Disabled = tab.IsConfigurationLocked;
        if (box.ButtonPressed != on) box.SetPressedNoSignal(on);
    }

    /// <summary>
    /// Finds the bank of the character, also before its page is opened (auto-sort works all the time), and then the
    /// page. The page may be made again, or show another character's bank.
    /// </summary>
    void Look()
    {
        if (GameAccess.CurrentGame is not { IsSaveLoaded: true } game) { Open(null); return; }
        if (!game.Entities.TryGetObjectById("MelvorBase:Bank", out GameEntity? entity) || entity is not BankEntity { Inventory: { } bank }) return;
        Open(bank);
        if (_bank == null) return;
        AddSetting();
        // (an older page may still be in the tree: the one in use stays in use for as long as it shows this bank)
        if (_page != null && GodotObject.IsInstanceValid(_page) && _page.IsInsideTree() && ShowIn(_page)) return;
        if (GameAccess.FindNode<BankInventoryComponentView>() is { } page) ShowIn(page);
    }

    /// <summary>Puts the free grid and the tick boxes in the bank's page. False while the page does not show this bank (yet).</summary>
    bool ShowIn(BankInventoryComponentView page)
    {
        if (s_inventory!.GetValue(page) != _bank) return false;
        if ((s_tabView!.GetValue(page) as StackableInventoryView)?.GridScroller is not { } grid) return false;
        if (_view is not { Alive: true } || _view.Grid != grid)
        {
            _views.RemoveAll(v => !v.Alive);
            _view = _views.Find(v => v.Grid == grid);
            if (_view == null) _views.Add(_view = new GridView(grid));
        }
        _page = page;
        _view.Layouts = _layouts!;
        AddBoxes(page);
        return true;
    }

    void Open(BankInventoryComponent? bank)
    {
        if (ReferenceEquals(bank, _bank)) return;
        // (the page may outlive the bank: it shows the game's own grid until the next bank's layouts are read)
        if (_view is { Alive: true }) _view.Tick(GridLines.Off, off: true);
        _layouts?.Close();
        _layouts = null;
        _bank = null;
        if (bank == null) return;
        try { _layouts = new Layouts(bank, Path.Combine(_ctx.Directory, "layouts", SaveName() + ".json"), _ctx.Log); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)   // (another program has it: Look tries again)
        {
            if (!_readFailed) _ctx.Log("The layout could not be read, trying again: " + e.Message);
            _readFailed = true;
            return;
        }
        _readFailed = false;
        _bank = bank;
        // (the page may stay while another character's bank opens: the grid goes by the new layouts from now on)
        if (_view is { Alive: true }) _view.Layouts = _layouts;
    }

    static string SaveName()
    {
        string id = s_saveId?.GetValue(null)?.ToString() ?? "";
        return id == "" ? "save" : string.Concat(id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
    }

    /// <summary>The tick boxes, next to the bank's sort buttons.</summary>
    void AddBoxes(BankInventoryComponentView page)
    {
        if (_box != null && GodotObject.IsInstanceValid(_box)) return;
        if (s_sortAll?.GetValue(page) is not Button sort || sort.GetParent() is not Container row) return;
        CheckBox box = _box = Ui.TickBox(sort, "BankGridBox", Lang.T("Free grid"),
            Lang.T("Any item in any spot of this tab. A locked item keeps its spot, also when you sort or run out of it."));
        box.Toggled += on =>
        {
            if (_bank == null || _layouts == null) return;
            BankTabInventory tab = _bank.SelectedTab;
            if (on) { _layouts.SetFree(tab, true); return; }
            box.SetPressedNoSignal(true);   // (stays on until it is confirmed)
            Layouts layouts = _layouts;
            Ui.Ask(page, Lang.T("Turn off the free grid?"),
                Lang.T("The items in this tab go back to the game's normal layout. Your spots and gaps in it are forgotten, and this cannot be undone."),
                Lang.T("Turn off"), Lang.T("Cancel"), () => { if (_layouts == layouts) layouts.SetFree(tab, false); });
        };
        row.AddChild(box);
        row.MoveChild(box, sort.GetIndex() + 1);
        // (after the game's own handlers, which sort)
        sort.Pressed += () => { if (_bank != null) _layouts?.SortPressed(_bank.InventoryTabs); };
        if (s_sortTab?.GetValue(page) is Button sortTab) sortTab.Pressed += () => { if (_bank != null) _layouts?.SortPressed(new[] { _bank.SelectedTab }); };
        AddSortBox(SortKind.Manual, Lang.T("No manual sort"), Lang.T("The game's Sort buttons leave this tab alone. Every tab has its own choice."));
        AddSortBox(SortKind.Auto, Lang.T("No auto-sort"), Lang.T("The game's auto-sort leaves this tab alone. Every tab has its own choice."));

        void AddSortBox(SortKind kind, string text, string tip)
        {
            CheckBox sortBox = Ui.TickBox(sort, "BankGridNoSort" + kind, text, tip);
            sortBox.Toggled += off => { if (_bank != null) _layouts?.SetOff(kind, _bank.SelectedTab, off); };
            row.AddChild(sortBox);
            _sortBoxes[kind] = sortBox;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    void AddWindow(ModContext ctx) => ctx.AddWindow(Lang.T("Bank Grid"), ToggleWindow);

    /// <summary>Show Grid, and the way to the other options, under the sorting type in the bank's settings.</summary>
    void AddSetting()
    {
        if (_settingRow != null && GodotObject.IsInstanceValid(_settingRow)) return;
        if (GameAccess.FindNode<BankSettingsView>() is not { } view || s_sortingOption?.GetValue(view) is not OptionButton like) return;
        if (like.GetParent() is not Control row || row.GetParent() is not Container list) return;
        var rows = new VBoxContainer { Name = "BankGridSetting" };
        rows.AddThemeConstantOverride("separation", 8);
        rows.AddChild(Ui.SettingRow(Lang.T("Show Grid"), Lang.T("Shows the empty spots of a Bank Tab as a grid."), _gridPick = GridPick(like.ThemeTypeVariation)));
        rows.AddChild(Ui.SettingRow(Lang.T("Bank Grid Options"), Lang.T("The color and brightness of the grid. Also in the Mods menu."), Ui.SmallButton(Lang.T("Open"), ToggleWindow)));
        _settingRow = rows;
        list.AddChild(rows);
        list.MoveChild(rows, row.GetIndex() + 1);
    }

    OptionButton GridPick(StringName style) => Ui.Pick(style, new[] { Lang.T("Free grid tabs only"), Lang.T("On"), Lang.T("Off") }, (int)_settings.GridLines, index =>
    {
        _settings.GridLines = (GridLines)index;
        if (_gridPick != null && GodotObject.IsInstanceValid(_gridPick) && _gridPick.Selected != index) _gridPick.Selected = index;
        SaveSettings();
    });

    /// <summary>The mod's options window, opened from the Mods menu or the bank's settings.</summary>
    void ToggleWindow()
    {
        if (_window != null && GodotObject.IsInstanceValid(_window)) { _window.QueueFree(); _window = null; return; }
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 12);
        list.AddChild(Ui.SettingRow(Lang.T("Show Grid"), Lang.T("Shows the empty spots of a Bank Tab as a grid."), GridPick("TexturedOptionButtonLight")));
        Control color = Ui.HexField(_settings.GridColor, hex => { _settings.GridColor = hex; SaveSettings(); }, out Action<string> showColor);
        Control brightness = Ui.Percent(MinBrightness, MaxBrightness, _settings.GridBrightness, percent => { _settings.GridBrightness = percent; SaveSettings(); }, out Action<int> showBrightness);
        list.AddChild(Ui.SettingRow(Lang.T("Grid Color"), Lang.T("A hex color, such as #FFFFFF for white."), Ui.WithReset(color,
            Lang.T("Back to white (#FFFFFF)."), () => { _settings.GridColor = DefaultColor; showColor(DefaultColor); SaveSettings(); })));
        list.AddChild(Ui.SettingRow(Lang.T("Grid Brightness"), Lang.T("How clearly the grid shows, also while you move an Item. Type a number from 10 to 200, or use the slider."), Ui.WithReset(brightness,
            Lang.T("Back to 100%."), () => { _settings.GridBrightness = 100; showBrightness(100); SaveSettings(); })));
        CanvasLayer? window = null;
        window = _window = Ui.Window(_ctx.Tree.Root, "BankGridOptions", Lang.T("Bank Grid"), list, Lang.T("Close"), () => { if (_window == window) _window = null; });
    }

    void SaveSettings()
    {
        GridView.SetLook(Color.FromHtml(_settings.GridColor), _settings.GridBrightness);
        try { File.WriteAllText(_settingsFile, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) { _ctx.Log("settings.json could not be written: " + e.Message); }
    }
}

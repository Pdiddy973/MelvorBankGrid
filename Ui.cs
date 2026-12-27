using System;
using GamesByMalcs.Melvor2.CustomControls;
using Godot;

namespace BankGrid;

/// <summary>
/// The mod's buttons, question and setting, made of the game's own styles so they look like the rest of the bank.
/// A style that a game update takes away is left out: the control then shows in the game's default look.
/// </summary>
static class Ui
{
    const string Panels = "res://Assets/UI/StyleBoxes/", Labels = "res://Assets/Styles/LabelSettings/";

    static T? Load<T>(string path) where T : Resource => ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as T : null;

    /// <summary>A tick box as large as this button of the game. (The game's own style for tick boxes is much larger.)</summary>
    public static CheckBox TickBox(Button like, string name, string text, string tip)
    {
        var box = new CheckBox { Name = name, Text = text, TooltipText = tip, SizeFlagsVertical = like.SizeFlagsVertical, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        foreach (string style in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            box.AddThemeStyleboxOverride(style, like.GetThemeStylebox(style));
        box.AddThemeFontOverride("font", like.GetThemeFont("font"));
        box.AddThemeFontSizeOverride("font_size", like.GetThemeFontSize("font_size"));
        // (the game's tick boxes have white text, its buttons have not; a ticked one stays the colour of the button, too)
        foreach (string color in new[] { "font_color", "font_pressed_color", "font_focus_color" })
            box.AddThemeColorOverride(color, like.GetThemeColor("font_color"));
        foreach (string color in new[] { "font_hover_color", "font_hover_pressed_color" })
            box.AddThemeColorOverride(color, like.GetThemeColor("font_hover_color"));
        box.AddThemeConstantOverride("h_separation", 4);
        box.AddThemeConstantOverride("icon_max_width", 16);
        return box;
    }

    /// <summary>A question over the page, like the game's own. Esc, a click next to it and the second button all mean no; the first one is red.</summary>
    public static void Ask(Control page, string title, string text, string yes, string no, Action onYes)
    {
        // (the page around the bank: the first parent that does not lay out its children)
        Control host = page;
        while (host.GetParent() is Control parent)
        {
            host = parent;
            if (host is not Container) break;
        }

        var popup = new PanelContainerPopup { Name = "BankGridQuestion" };
        popup.AddThemeStyleboxOverride("panel", Load<StyleBox>("res://Assets/Styles/Panel/panel_flat_popup_background.tres") ?? new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.75f) });
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(440, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        SetPanel(frame, "panel_textured_enemy_options_16x");
        var inner = new PanelContainer();
        SetPanel(inner, "panel_inner_1_8x");
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 16);
        list.AddChild(Text(title, "fs16_bold_shop_quantity", HorizontalAlignment.Center));
        list.AddChild(Text(text, "fs14_regular_shop_quantity", HorizontalAlignment.Center));
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 16);
        Button yesButton = PopupButton(yes, "TexturedButtonCancel8x"), noButton = PopupButton(no, "TexturedButton8x");
        yesButton.Pressed += () => { popup.Close(); onYes(); };
        noButton.Pressed += popup.Close;
        buttons.AddChild(yesButton);
        buttons.AddChild(noButton);
        list.AddChild(buttons);
        inner.AddChild(list);
        frame.AddChild(inner);
        popup.AddChild(frame);
        popup.Closed += (_, _) => popup.QueueFree();
        host.AddChild(popup);
        popup.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        popup.Open();
    }

    static Button PopupButton(string text, string style)
    {
        var button = new Button { Text = text, ThemeTypeVariation = style, CustomMinimumSize = new Vector2(150, 0), MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        button.AddThemeFontSizeOverride("font_size", 16);
        return button;
    }

    static void SetPanel(PanelContainer panel, string style)
    {
        if (Load<StyleBox>(Panels + style + ".tres") is { } box) panel.AddThemeStyleboxOverride("panel", box);
    }

    static Label Text(string text, string style, HorizontalAlignment alignment = HorizontalAlignment.Left) => new()
    {
        Text = text, LabelSettings = Load<LabelSettings>(Labels + style + ".tres"), HorizontalAlignment = alignment, AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };

    /// <summary>
    /// A window over everything, also outside the bank, made like the game's own questions. Esc, a click next to it and
    /// its button close it.
    /// </summary>
    public static CanvasLayer Window(Node root, string name, string title, Control content, string close, Action onClosed)
    {
        var layer = new CanvasLayer { Name = name, Layer = 100 };
        var popup = new PanelContainerPopup { Theme = Load<Theme>("res://Assets/Styles/Themes/default.tres") };
        popup.AddThemeStyleboxOverride("panel", Load<StyleBox>("res://Assets/Styles/Panel/panel_flat_popup_background.tres") ?? new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.75f) });
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(620, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        SetPanel(frame, "panel_textured_enemy_options_16x");
        var inner = new PanelContainer();
        SetPanel(inner, "panel_inner_1_8x");
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 16);
        list.AddChild(Text(title, "fs16_bold_shop_quantity", HorizontalAlignment.Center));
        list.AddChild(content);
        Button closeButton = PopupButton(close, "TexturedButton8x");
        closeButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        closeButton.Pressed += popup.Close;
        list.AddChild(closeButton);
        inner.AddChild(list);
        frame.AddChild(inner);
        // (a click anywhere else in the window leaves a text field, which applies what was typed in it)
        frame.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true }) frame.GetViewport().GuiReleaseFocus(); };
        popup.AddChild(frame);
        popup.Closed += (_, _) => { layer.QueueFree(); onClosed(); };
        layer.AddChild(popup);
        root.AddChild(layer);
        popup.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        popup.Open();
        return layer;
    }

    /// <summary>A row of the settings: what it is about, and the control to set it with.</summary>
    public static Control SettingRow(string title, string text, Control control)
    {
        var row = new HBoxContainer();
        var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        texts.AddChild(Text(title, "fs14_bold_shop_quantity"));
        texts.AddChild(Text(text, "fs12_regular_grey"));
        control.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(texts);
        row.AddChild(control);
        return row;
    }

    /// <summary>A list to pick from, like the game's list of sorting types.</summary>
    public static OptionButton Pick(StringName style, string[] options, int selected, Action<int> onPick)
    {
        var pick = new OptionButton { ThemeTypeVariation = style };
        foreach (string option in options) pick.AddItem(option);
        pick.Selected = selected;
        pick.ItemSelected += index => onPick((int)index);
        return pick;
    }

    /// <summary>A control with a small Reset button after it.</summary>
    public static Control WithReset(Control control, string tip, Action onReset)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        Button reset = SmallButton(Lang.T("Reset"), () => { control.GetViewport()?.GuiReleaseFocus(); onReset(); });
        reset.TooltipText = tip;
        reset.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(control);
        row.AddChild(reset);
        return row;
    }

    public static Button SmallButton(string text, Action onPress)
    {
        var button = new Button { Text = text, ThemeTypeVariation = "TexturedButton4x", MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        button.Pressed += onPress;
        return button;
    }

    /// <summary>A color as #RRGGBB, from that or #RGB, with or without the #. Null when it is something else.</summary>
    public static string? Hex(string? text)
    {
        string hex = (text ?? "").Trim().TrimStart('#').ToUpperInvariant();
        if (hex.Length is not (3 or 6)) return null;
        foreach (char c in hex) if (!char.IsAsciiHexDigit(c)) return null;
        return "#" + (hex.Length == 6 ? hex : string.Concat(hex[0], hex[0], hex[1]) + string.Concat(hex[1], hex[2], hex[2]));
    }

    /// <summary>A field for a hex color, with the color next to it. What is not a color is put back when the field is left.</summary>
    public static Control HexField(string hex, Action<string> onChange, out Action<string> show)
    {
        var row = new HBoxContainer();
        var sample = new ColorRect { CustomMinimumSize = new Vector2(20, 20), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Color = Color.FromHtml(hex) };
        var field = new LineEdit { Text = hex, MaxLength = 7, CustomMinimumSize = new Vector2(96, 0), SelectAllOnFocus = true };
        field.TextChanged += text =>
        {
            // (three digits may be the start of six: those count when the field is left)
            if (text.Trim().TrimStart('#').Length == 6 && Hex(text) is { } color) Use(color);
        };
        field.TextSubmitted += _ => field.ReleaseFocus();
        field.FocusExited += () =>
        {
            if (Hex(field.Text) is { } color) Use(color);
            field.Text = hex;
        };
        row.AddChild(sample);
        row.AddChild(field);
        show = color => { hex = color; field.Text = color; sample.Color = Color.FromHtml(color); };
        return row;

        void Use(string color)
        {
            if (color == hex) return;
            hex = color;
            sample.Color = Color.FromHtml(color);
            onChange(color);
        }
    }

    /// <summary>A slider for a percentage, which is shown next to it.</summary>
    public static Control Percent(int min, int max, int value, Action<int> onChange, out Action<int> show)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        // (not with the mouse wheel: that scrolls the settings)
        var slider = new HSlider { MinValue = min, MaxValue = max, Step = 1, Value = value, Scrollable = false, CustomMinimumSize = new Vector2(130, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        // (a number typed in counts when Enter is pressed or the field is left; something else is put back)
        var number = new LineEdit { Text = value.ToString(), MaxLength = 3, Alignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(52, 0), SelectAllOnFocus = true, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Label percent = Text("%", "fs14_regular_shop_quantity");
        percent.AutowrapMode = TextServer.AutowrapMode.Off;
        percent.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        slider.ValueChanged += v => { number.Text = ((int)v).ToString(); onChange((int)v); };
        // (a number in range counts as it is typed; one out of range when the field is left, raised or lowered to fit)
        number.TextChanged += text =>
        {
            if (int.TryParse(text.Trim().TrimEnd('%'), out int typed) && typed >= min && typed <= max && typed != (int)slider.Value)
            {
                slider.SetValueNoSignal(typed);
                onChange(typed);
            }
        };
        number.TextSubmitted += _ => number.ReleaseFocus();
        number.FocusExited += () =>
        {
            if (int.TryParse(number.Text.Trim().TrimEnd('%'), out int typed)) slider.Value = Math.Clamp(typed, min, max);
            number.Text = ((int)slider.Value).ToString();
        };
        row.AddChild(slider);
        row.AddChild(number);
        row.AddChild(percent);
        show = v => { slider.SetValueNoSignal(v); number.Text = v.ToString(); };
        return row;
    }
}

// Signatures of the game types the mod uses, so it can be built without the game installed.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

namespace GamesByMalcs.Melvor2
{
    public class Game
    {
        public bool IsSaveLoaded => throw null!;
        public Data.DataRegistry<Entities.GameEntity> Entities => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.Saves
{
    public class SaveManager
    {
    }
}

namespace GamesByMalcs.Melvor2.Localization
{
    public class PluralString
    {
        public string GetPluralText(int quantity) => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.Data
{
    public class DataRegistry<T>
    {
        public bool TryGetObjectById(string id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? instance) => throw null!;
    }

    public abstract class NamespacedObject
    {
        public string Id => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.Data.Items
{
    public class Item : NamespacedObject
    {
        public Localization.PluralString DisplayName => throw null!;
        public Texture2D Icon => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.DataStructures
{
    public enum CollectionChangedAction { Add = 0, Remove = 1, Move = 2, Replace = 3, Reset = 4, Sort = 5, RemoveAll = 6 }

    public class CollectionChangedEventArgs<T> : EventArgs
    {
        public CollectionChangedAction Action => throw null!;
        public IReadOnlyList<T>? NewItems => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.CustomControls
{
    public enum DragSection { None, Top, Bottom, Left, Right }

    public class DragEventArgs : EventArgs
    {
        public int From => throw null!;
        public string FromGroup => throw null!;
    }

    public class DragData : RefCounted
    {
        public int Index => throw null!;
        public string Group => throw null!;
    }

    public class PanelContainerPopup : PanelContainer
    {
        public event EventHandler? Closed { add => throw null!; remove => throw null!; }
        public void Open() => throw null!;
        public void Close() => throw null!;
    }

    public class ScrollHelper : Node
    {
        public bool VScrollEnabled { get => throw null!; set => throw null!; }
    }

    public abstract class GridScroller<TChild> : Control
    {
        public int ChildCount { get => throw null!; set => throw null!; }
        public Vector2 ChildMargins { get => throw null!; set => throw null!; }
        public Vector2 ChildSize { get => throw null!; set => throw null!; }
    }
}

namespace GamesByMalcs.Melvor2.Components.Inventories
{
    public interface IReadonlyItemStack
    {
        Data.Items.Item Item { get; }
        bool IsSelected { get; }
        bool IsLocked { get; }
    }

    public class ItemStack : IReadonlyItemStack
    {
        public Data.Items.Item Item => throw null!;
        public bool IsSelected { get => throw null!; set => throw null!; }
        public bool IsLocked { get => throw null!; set => throw null!; }
    }

    public class StackableInventory
    {
        public event EventHandler<DataStructures.CollectionChangedEventArgs<IReadonlyItemStack>>? StacksChanged { add => throw null!; remove => throw null!; }
        public IReadOnlyList<IReadonlyItemStack> Stacks => throw null!;
        public int SelectedStackCount => throw null!;
        public bool IsConfigurationLocked { get => throw null!; set => throw null!; }
        public int GetStackCount(Data.Items.Item item) => throw null!;
        public bool IsStackAtIndexSelected(int index) => throw null!;
        public void SortItems(IComparer<ItemStack> comparer) => throw null!;
    }

    public class InventoryComponent
    {
    }

    public class ItemStackButton : BaseButton
    {
        public event EventHandler<CustomControls.DragEventArgs>? DragDropped { add => throw null!; remove => throw null!; }
        public bool CanDrag { get => throw null!; set => throw null!; }
        public bool CanDrop { get => throw null!; set => throw null!; }
        public IReadonlyItemStack Stack => throw null!;
    }

    public class ItemStackGridScroller : CustomControls.GridScroller<ItemStackButton>
    {
        public string StackDragGroup => throw null!;
        public Entities.Bank.BankInventoryQuery Query { get => throw null!; set => throw null!; }
    }

    public class StackableInventoryView : MarginContainer
    {
        public ItemStackGridScroller GridScroller => throw null!;
    }
}

namespace GamesByMalcs.Melvor2.Entities
{
    public abstract class GameEntity
    {
    }
}

namespace GamesByMalcs.Melvor2.Entities.Bank
{
    public class BankEntity : GameEntity
    {
        public BankInventoryComponent Inventory => throw null!;
    }

    public class BankSettingsView : Node
    {
    }

    public enum ItemSortingType { Default = 0, Custom = 7 }

    public class BankInventoryQuery
    {
        public BankTabInventory Tab => throw null!;
    }

    public class BankTabInventory : Components.Inventories.StackableInventory
    {
        public string Label { get => throw null!; set => throw null!; }
        public bool AssociatedTagMatches(Data.Items.Item item) => throw null!;
    }

    public class BankInventoryComponent : Components.Inventories.InventoryComponent
    {
        public ReadOnlyCollection<BankTabInventory> InventoryTabs => throw null!;
        public BankTabInventory SelectedTab { get => throw null!; set => throw null!; }
        public bool AutoSort { get => throw null!; set => throw null!; }
        public ItemSortingType ItemSortingType { get => throw null!; set => throw null!; }
        public Dictionary<Data.Items.Item, BankTabInventory> DefaultItemTabs => throw null!;
        public void SortItemsInTab(BankTabInventory tab) => throw null!;
        public bool TryGetTabForItem(Data.Items.Item item, out BankTabInventory tab) => throw null!;
    }

    public class BankInventoryComponentView : PanelContainer
    {
    }
}

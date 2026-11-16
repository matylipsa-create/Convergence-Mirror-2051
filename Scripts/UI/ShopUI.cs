using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ConquerOfDarkness;
using Godot;
using Convergence.Core;
using Sinerys.Core.Persistence;

namespace Convergence.UI;

[GlobalClass]
public partial class ShopUI : Control
{
    private const string ShopDataPath = "res://Data/Shop/camp_shop.json";
    private static readonly string[] SharedMedkitItemIds = { "medkit_small", "medkit_large" };
    private readonly List<ShopItemDefinition> _items = new();
    private ItemList _itemsList = null!;
    private Label _pointsLabel = null!;
    private Label _descriptionLabel = null!;
    private Label _statusLabel = null!;
    private Button _buyButton = null!;
    private int _selectedIndex = -1;
    private bool _purchaseInProgress;

    [Signal]
    public delegate void ClosedEventHandler();

    internal int CatalogItemCount => _items.Count;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        LoadShopData();
        BuildInterface();
        RefreshShop();
        UiNavigation.ConfigureAllButtons(this);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
            CloseShop();
    }

    private void LoadShopData()
    {
        if (!Godot.FileAccess.FileExists(ShopDataPath))
            throw new FileNotFoundException($"Shop catalog was not found: '{ShopDataPath}'.");

        using Godot.FileAccess file = Godot.FileAccess.Open(
                ShopDataPath,
                Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open shop catalog '{ShopDataPath}'.");

        ShopCatalog catalog;
        try
        {
            catalog = JsonSerializer.Deserialize<ShopCatalog>(
                    file.GetAsText(),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException($"Shop catalog '{ShopDataPath}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Shop catalog '{ShopDataPath}' contains invalid JSON.", exception);
        }

        if (catalog.SchemaVersion != 1 ||
            !string.Equals(catalog.ShopId, "camp_shop", StringComparison.Ordinal) ||
            catalog.Items is null ||
            catalog.Items.Count == 0)
        {
            throw new InvalidDataException($"Shop catalog '{ShopDataPath}' has an invalid header or item list.");
        }

        var itemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ShopItemDefinition? item in catalog.Items)
        {
            if (item is null ||
                string.IsNullOrWhiteSpace(item.Id) ||
                string.IsNullOrWhiteSpace(item.Name) ||
                string.IsNullOrWhiteSpace(item.Description) ||
                item.Price <= 0 ||
                item.Stock <= 0 ||
                !itemIds.Add(item.Id))
            {
                throw new InvalidDataException(
                    $"Shop catalog '{ShopDataPath}' contains an invalid or duplicate item.");
            }

            _items.Add(item);
        }
    }

    private void BuildInterface()
    {
        var backdrop = new ColorRect
        {
            Color = new Color(0.008f, 0.014f, 0.028f, 0.88f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(680.0f, 500.0f)
        };
        panel.AnchorLeft = 0.5f;
        panel.AnchorTop = 0.5f;
        panel.AnchorRight = 0.5f;
        panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -340.0f;
        panel.OffsetTop = -250.0f;
        panel.OffsetRight = 340.0f;
        panel.OffsetBottom = 250.0f;
        AddChild(panel);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 10);
        panel.AddChild(layout);

        layout.AddChild(new Label
        {
            Text = "SS ALLUVION  //  TIENDA DE CAMPAÑA",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        _pointsLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0.0f, 28.0f)
        };
        layout.AddChild(_pointsLabel);

        var content = new HBoxContainer();
        content.AddThemeConstantOverride("separation", 14);
        content.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        layout.AddChild(content);

        _itemsList = new ItemList
        {
            CustomMinimumSize = new Vector2(370.0f, 300.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _itemsList.ItemSelected += OnItemSelected;
        content.AddChild(_itemsList);

        var details = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(230.0f, 0.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        details.AddChild(new Label { Text = "DETALLE DEL SUMINISTRO" });
        _descriptionLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        details.AddChild(_descriptionLabel);
        _statusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        details.AddChild(_statusLabel);
        content.AddChild(details);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        layout.AddChild(buttons);

        _buyButton = new Button
        {
            Text = "COMPRAR",
            CustomMinimumSize = new Vector2(0.0f, 44.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _buyButton.Pressed += BuySelectedItemAsync;
        buttons.AddChild(_buyButton);

        var closeButton = new Button
        {
            Text = "CERRAR",
            CustomMinimumSize = new Vector2(160.0f, 44.0f)
        };
        closeButton.Pressed += CloseShop;
        buttons.AddChild(closeButton);
    }

    private void RefreshShop()
    {
        SaveManager saveManager = GetNode<SaveManager>("/root/SaveManager");
        _pointsLabel.Text = $"PUNTOS DISPONIBLES: {saveManager.CurrentData.TotalCurrency}";
        _itemsList.Clear();

        for (int index = 0; index < _items.Count; index++)
        {
            ShopItemDefinition item = _items[index];
            int itemIndex = _itemsList.ItemCount;
            _itemsList.AddItem(
                $"{item.Name}  //  {item.Price} pts  //  {GetInventoryStatus(item, saveManager)}");
            _itemsList.SetItemDisabled(itemIndex, IsInventoryFull(item, saveManager));
        }

        _selectedIndex = _items.Count > 0 ? Mathf.Clamp(_selectedIndex, 0, _items.Count - 1) : -1;
        if (_selectedIndex >= 0)
        {
            _itemsList.Select(_selectedIndex);
            UpdateSelection();
        }
        else
        {
            UpdateSelection();
        }
    }

    private void OnItemSelected(long index)
    {
        _selectedIndex = (int)index;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _items.Count)
        {
            _descriptionLabel.Text = "No hay suministros disponibles.";
            _buyButton.Disabled = true;
            return;
        }

        ShopItemDefinition item = _items[_selectedIndex];
        SaveManager saveManager = GetNode<SaveManager>("/root/SaveManager");
        _descriptionLabel.Text =
            $"{item.Description}\n\nCategoría: {item.Category}\n" +
            $"Precio: {item.Price} puntos\nInventario: {GetInventoryStatus(item, saveManager)}";
        _buyButton.Disabled = _purchaseInProgress || IsInventoryFull(item, saveManager);
    }

    private async void BuySelectedItemAsync()
    {
        if (_purchaseInProgress || _selectedIndex < 0 || _selectedIndex >= _items.Count)
            return;

        ShopItemDefinition item = _items[_selectedIndex];
        _purchaseInProgress = true;
        _buyButton.Disabled = true;
        _statusLabel.Text = "Procesando compra...";
        try
        {
            IReadOnlyCollection<string>? sharedStockItemIds = IsMedkit(item.Id)
                ? SharedMedkitItemIds
                : null;
            ShopPurchaseResult result = await LootRewardManager.Instance.TryPurchaseShopItemAsync(
                item.Id,
                item.Price,
                item.Stock,
                sharedStockItemIds: sharedStockItemIds,
                sharedStockLimit: sharedStockItemIds is null ? 0 : PlayerController.MaxMedkits);
            _statusLabel.Text = result switch
            {
                ShopPurchaseResult.Purchased => item.Category == "permanent"
                    ? $"Adquirido: {item.Name}. Se aplica en el próximo despliegue."
                    : $"Adquirido: {item.Name}.",
                ShopPurchaseResult.InsufficientFunds => "No tenés puntos suficientes.",
                ShopPurchaseResult.OutOfStock => "Ya alcanzaste el límite de stock de este suministro.",
                ShopPurchaseResult.SaveFailed => "No se pudo guardar la compra; los puntos fueron restituidos.",
                _ => throw new ArgumentOutOfRangeException(nameof(result), result, "Unknown shop result.")
            };
            RefreshShop();
        }
        finally
        {
            _purchaseInProgress = false;
            UpdateSelection();
        }
    }

    private static string GetInventoryKey(string itemId) => $"shop_item:{itemId}";

    private static bool IsMedkit(string itemId) =>
        string.Equals(itemId, "medkit_small", StringComparison.Ordinal) ||
        string.Equals(itemId, "medkit_large", StringComparison.Ordinal);

    private static bool IsInventoryFull(ShopItemDefinition item, SaveManager saveManager)
    {
        Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
        if (IsMedkit(item.Id))
            return (long)GetOwnedCount(inventory, "medkit_small") +
                   GetOwnedCount(inventory, "medkit_large") >= PlayerController.MaxMedkits;

        int itemLimit = string.Equals(item.Id, "armor_patch", StringComparison.Ordinal)
            ? PlayerController.MaxArmorPatches
            : item.Stock;
        return GetOwnedCount(inventory, item.Id) >= itemLimit;
    }

    private static string GetInventoryStatus(ShopItemDefinition item, SaveManager saveManager)
    {
        if (IsMedkit(item.Id))
        {
            long medkitCount =
                (long)GetOwnedCount(saveManager.CurrentData.PowerUpsInventory, "medkit_small") +
                GetOwnedCount(saveManager.CurrentData.PowerUpsInventory, "medkit_large");
            return $"{medkitCount}/{PlayerController.MaxMedkits} botiquines";
        }

        return $"{GetOwnedCount(saveManager.CurrentData.PowerUpsInventory, item.Id)}/{item.Stock}";
    }

    private static int GetOwnedCount(Dictionary<string, int> inventory, string itemId)
    {
        inventory.TryGetValue(GetInventoryKey(itemId), out int count);
        if (count < 0)
            throw new InvalidOperationException($"Shop inventory count for '{itemId}' is invalid.");
        return count;
    }

    private void CloseShop()
    {
        EmitSignal(SignalName.Closed);
        QueueFree();
    }

    private sealed class ShopCatalog
    {
        public int SchemaVersion { get; set; }
        public string ShopId { get; set; } = string.Empty;
        public List<ShopItemDefinition?>? Items { get; set; }
    }

    private sealed class ShopItemDefinition
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int Price { get; set; }
        public int Stock { get; set; }
        public string Category { get; set; } = string.Empty;
    }
}

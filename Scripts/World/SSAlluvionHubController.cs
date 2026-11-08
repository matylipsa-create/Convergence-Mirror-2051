using Godot;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Sinerys.Vision.World;
using Sinerys.Core.Persistence;

namespace Convergence.World
{
    public enum HubModule
    {
        Shelter,
        Administration,
        Research,
        Hangar,
        Engineering,
        Lobby,
        Shop,
        Trade,
        None
    }

    public enum AegisPaintColor
    {
        Default,
        BloodRed,
        VoidBlack,
        SparkWhite,
        MetalfleshSilver
    }

    public enum AegisInkEffect
    {
        None,
        InkAura,
        PulseInk
    }

    public enum ShopItemRarity
    {
        Common,
        Rare,
        Epic,
        Legendary
    }

    public sealed record HubShopItem(
        string Id,
        string DisplayName,
        int Price,
        ShopItemRarity Rarity,
        string Description,
        Color Color);

    public partial class SSAlluvionHubController : ShelterCampController
    {
        private sealed record ShopUiRow(string ItemId, Label QuantityLabel, Button SellButton);

        private const string PaintInventoryPrefix = "hub_aegis_paint:";
        private const string DecalInventoryPrefix = "hub_aegis_decal:";
        private const string InkInventoryPrefix = "hub_aegis_ink:";
        private const string ShopInventoryPrefix = "shop_item:";
        private const string EquippedAegisPrefix = "hub_equipped_aegis:";
        private static readonly SemaphoreSlim WalletLock = new(1, 1);
        private static readonly IReadOnlyList<HubShopItem> ShopCatalog = new List<HubShopItem>
        {
            new("field_repair_kit", "Field Repair Kit", 100, ShopItemRarity.Common,
                "A basic repair supply.", RarityColor(ShopItemRarity.Common)),
            new("aegis_ink_coil", "A.E.G.I.S. Ink Coil", 400, ShopItemRarity.Rare,
                "A cosmetic ink-effect component.", RarityColor(ShopItemRarity.Rare)),
            new("void_reactor", "Void Reactor", 900, ShopItemRarity.Epic,
                "A high-grade reactor for future loadout integration.", RarityColor(ShopItemRarity.Epic)),
            new("omniversal_relic", "Omniversal Relic", 2500, ShopItemRarity.Legendary,
                "A rare collectible from beyond the Mirror.", RarityColor(ShopItemRarity.Legendary))
        };
        private static readonly Dictionary<string, int> UpgradePrices = new(StringComparer.Ordinal)
        {
            ["RapidFire"] = 500,
            ["ExtendedMag"] = 1500,
            ["IronSkin"] = 1000
        };
        private readonly HashSet<string> _purchasedUpgrades = new(StringComparer.Ordinal);
        private readonly List<OmniLight3D> _hubLights = new();
        private readonly List<ShopUiRow> _shopUiRows = new();
        private Node3D? _aegisPreview;
        private StandardMaterial3D? _aegisPaintMaterial;
        private StandardMaterial3D? _aegisInkMaterial;
        private OmniLight3D? _aegisCoreLight;
        private Label3D? _aegisDecalLabel;
        private Label? _hubPointsLabel;
        private Label? _hubStatusLabel;
        private AegisPaintColor _aegisPaintColor;
        private AegisInkEffect _aegisInkEffect;
        private string _aegisDecal = "none";
        private float _inkPulseTime;
        private double _visualRefreshTimer;
        private int _lastVisualTier = -1;

        [Export] public HubModule CurrentModule { get; private set; } = HubModule.Shelter;
        public int CurrentPoints => GetSaveManager().CurrentData.TotalCurrency;
        public string EquippedAegisId { get; private set; } = string.Empty;
        public AegisPaintColor CurrentAegisPaintColor => _aegisPaintColor;
        public AegisInkEffect CurrentAegisInkEffect => _aegisInkEffect;
        public string CurrentAegisDecal => _aegisDecal;
        public IReadOnlyCollection<string> PurchasedUpgrades => _purchasedUpgrades;
        public IReadOnlyList<HubShopItem> AvailableShopItems => ShopCatalog;

        [Signal]
        public delegate void PointsChangedEventHandler(int points);

        [Signal]
        public delegate void UpgradePurchasedEventHandler(string upgradeId);

        [Signal]
        public delegate void AegisEquippedEventHandler(string aegisId);

        [Signal]
        public delegate void AegisCustomizationChangedEventHandler(int paintColor, string decal, int inkEffect);

        [Signal]
        public delegate void HubVisualTierChangedEventHandler(int tier);

        [Signal]
        public delegate void TradeCompletedEventHandler(string itemId, int quantity, int pointsEarned);

        public override void _Ready()
        {
            base._Ready();
            BuildAegisPreview();
            BuildHubLights();
            _purchasedUpgrades.Clear();
            foreach (KeyValuePair<string, int> entry in GetSaveManager().CurrentData.PowerUpsInventory)
            {
                if (entry.Key.StartsWith("hub_upgrade:", StringComparison.Ordinal) && entry.Value > 0)
                    _purchasedUpgrades.Add(entry.Key["hub_upgrade:".Length..]);
                else if (entry.Key.StartsWith("hub_equipped_aegis:", StringComparison.Ordinal) && entry.Value > 0)
                    EquippedAegisId = entry.Key["hub_equipped_aegis:".Length..];
            }

            _aegisPaintColor = ReadSavedEnum(PaintInventoryPrefix, AegisPaintColor.Default);
            _aegisInkEffect = ReadSavedEnum(InkInventoryPrefix, AegisInkEffect.None);
            _aegisDecal = ReadSavedString(DecalInventoryPrefix, "none");
            ApplyAegisCustomization();
            BuildHubInterface();
            GD.Print("[SS Alluvion] Hub initialized. Welcome aboard, Carrier.");
            EmitSignal(SignalName.PointsChanged, CurrentPoints);
            UpdateHubVisuals();
        }

        public override void _Process(double delta)
        {
            _visualRefreshTimer -= delta;
            if (_visualRefreshTimer <= 0.0)
            {
                UpdateHubVisuals();
                _visualRefreshTimer = 0.5;
            }

            if (_aegisInkEffect != AegisInkEffect.PulseInk || _aegisCoreLight is null)
                return;

            _inkPulseTime += (float)delta;
            _aegisCoreLight.LightEnergy = 0.35f + (Mathf.Sin(_inkPulseTime * 3.2f) + 1.0f) * 0.4f;
        }

        public async Task<bool> AddPoints(int amount)
        {
            ValidatePointAmount(amount);
            if (amount == 0)
                return true;

            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                int previousPoints = saveManager.CurrentData.TotalCurrency;
                long updatedPoints = (long)previousPoints + amount;
                if (updatedPoints > int.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(amount), "Point balance would exceed its supported maximum.");
                saveManager.CurrentData.TotalCurrency = (int)updatedPoints;
                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    GD.PushError($"[SS Alluvion] No se pudieron guardar {amount} puntos.");
                    return false;
                }

                EmitSignal(SignalName.PointsChanged, saveManager.CurrentData.TotalCurrency);
                GD.Print($"[SS Alluvion] +{amount} puntos. Total: {saveManager.CurrentData.TotalCurrency}");
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> SpendPoints(int amount)
        {
            ValidatePointAmount(amount);
            if (amount == 0)
                return true;

            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                int previousPoints = saveManager.CurrentData.TotalCurrency;
                if (previousPoints < amount)
                {
                    GD.Print($"[SS Alluvion] Puntos insuficientes. Necesitás {amount}, tenés {previousPoints}.");
                    return false;
                }

                saveManager.CurrentData.TotalCurrency = previousPoints - amount;
                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    GD.PushError($"[SS Alluvion] No se pudo guardar el gasto de {amount} puntos.");
                    return false;
                }

                EmitSignal(SignalName.PointsChanged, saveManager.CurrentData.TotalCurrency);
                GD.Print($"[SS Alluvion] -{amount} puntos. Total: {saveManager.CurrentData.TotalCurrency}");
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> PurchaseUpgradeAsync(string upgradeId)
        {
            if (string.IsNullOrWhiteSpace(upgradeId))
                throw new ArgumentException("Upgrade ID cannot be empty.", nameof(upgradeId));
            if (!UpgradePrices.TryGetValue(upgradeId, out int price))
                throw new ArgumentOutOfRangeException(nameof(upgradeId), upgradeId, "Unknown hub upgrade.");

            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                string inventoryKey = $"hub_upgrade:{upgradeId}";
                if (saveManager.CurrentData.PowerUpsInventory.ContainsKey(inventoryKey))
                    return false;

                int previousPoints = saveManager.CurrentData.TotalCurrency;
                if (previousPoints < price)
                    return false;

                saveManager.CurrentData.TotalCurrency = previousPoints - price;
                saveManager.CurrentData.PowerUpsInventory[inventoryKey] = 1;
                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    saveManager.CurrentData.PowerUpsInventory.Remove(inventoryKey);
                    GD.PushError($"[SS Alluvion] No se pudo guardar la compra de {upgradeId}.");
                    return false;
                }

                _purchasedUpgrades.Add(upgradeId);
                EmitSignal(SignalName.PointsChanged, saveManager.CurrentData.TotalCurrency);
                EmitSignal(SignalName.UpgradePurchased, upgradeId);
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> TryEquipAegisAsync(string aegisId)
        {
            if (string.IsNullOrWhiteSpace(aegisId))
                throw new ArgumentException("AEGIS ID cannot be empty.", nameof(aegisId));

            string requestedAegisId = aegisId.Trim();
            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                Dictionary<string, int> previousEquipment = new(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> entry in saveManager.CurrentData.PowerUpsInventory)
                {
                    if (entry.Key.StartsWith("hub_equipped_aegis:", StringComparison.Ordinal))
                        previousEquipment.Add(entry.Key, entry.Value);
                }

                foreach (string key in previousEquipment.Keys)
                    saveManager.CurrentData.PowerUpsInventory.Remove(key);
                saveManager.CurrentData.PowerUpsInventory[$"hub_equipped_aegis:{requestedAegisId}"] = 1;

                if (!await saveManager.SaveGameAsync())
                {
                    List<string> equippedKeys = new();
                    foreach (string key in saveManager.CurrentData.PowerUpsInventory.Keys)
                    {
                        if (key.StartsWith("hub_equipped_aegis:", StringComparison.Ordinal))
                            equippedKeys.Add(key);
                    }

                    foreach (string key in equippedKeys)
                        saveManager.CurrentData.PowerUpsInventory.Remove(key);
                    foreach (KeyValuePair<string, int> entry in previousEquipment)
                        saveManager.CurrentData.PowerUpsInventory[entry.Key] = entry.Value;
                    GD.PushError($"[SS Alluvion] No se pudo guardar el AEGIS equipado: {requestedAegisId}.");
                    return false;
                }

                EquippedAegisId = requestedAegisId;
                EmitSignal(SignalName.AegisEquipped, EquippedAegisId);
                GD.Print($"[SS Alluvion] AEGIS equipado: {EquippedAegisId}");
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> TradeInventoryItemAsync(string itemId, int quantity, int pointsPerItem)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("Item ID cannot be empty.", nameof(itemId));
            if (quantity <= 0)
                throw new ArgumentOutOfRangeException(nameof(quantity));
            ValidatePointAmount(pointsPerItem);

            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                if (!saveManager.CurrentData.PowerUpsInventory.TryGetValue(itemId, out int owned) ||
                    owned < quantity)
                {
                    return false;
                }

                int pointsEarned = checked(quantity * pointsPerItem);
                int previousPoints = saveManager.CurrentData.TotalCurrency;
                long updatedPoints = (long)previousPoints + pointsEarned;
                if (updatedPoints > int.MaxValue)
                    throw new InvalidOperationException("Trade would exceed the supported point balance.");
                saveManager.CurrentData.TotalCurrency = (int)updatedPoints;
                if (owned == quantity)
                    saveManager.CurrentData.PowerUpsInventory.Remove(itemId);
                else
                    saveManager.CurrentData.PowerUpsInventory[itemId] = owned - quantity;

                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    saveManager.CurrentData.PowerUpsInventory[itemId] = owned;
                    GD.PushError($"[SS Alluvion] No se pudo guardar el intercambio de {itemId}.");
                    return false;
                }

                EmitSignal(SignalName.PointsChanged, saveManager.CurrentData.TotalCurrency);
                UpdateHubVisuals();
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> PurchaseShopItemAsync(string itemId)
        {
            HubShopItem item = FindShopItem(itemId);
            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                string inventoryKey = $"{ShopInventoryPrefix}{item.Id}";
                saveManager.CurrentData.PowerUpsInventory.TryGetValue(inventoryKey, out int owned);
                if (saveManager.CurrentData.TotalCurrency < item.Price || owned == int.MaxValue)
                    return false;

                int previousPoints = saveManager.CurrentData.TotalCurrency;
                saveManager.CurrentData.TotalCurrency -= item.Price;
                saveManager.CurrentData.PowerUpsInventory[inventoryKey] = owned + 1;
                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    if (owned == 0)
                        saveManager.CurrentData.PowerUpsInventory.Remove(inventoryKey);
                    else
                        saveManager.CurrentData.PowerUpsInventory[inventoryKey] = owned;
                    GD.PushError($"[SS Alluvion] Could not persist purchase of {item.Id}.");
                    return false;
                }

                EmitSignal(SignalName.PointsChanged, saveManager.CurrentData.TotalCurrency);
                EmitSignal(SignalName.UpgradePurchased, item.Id);
                UpdateHubVisuals();
                RefreshHubInterface();
                GD.Print($"[SS Alluvion] Purchased {item.DisplayName} ({item.Rarity}) for {item.Price} points.");
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> TradeWithHubAiAsync(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("Item ID cannot be empty.", nameof(itemId));
            if (quantity <= 0)
                throw new ArgumentOutOfRangeException(nameof(quantity));

            HubShopItem item = FindShopItem(itemId);
            int offerPerItem = Math.Max(1, item.Price / 2);
            int totalOffer = checked(quantity * offerPerItem);
            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                string inventoryKey = $"{ShopInventoryPrefix}{item.Id}";
                if (!saveManager.CurrentData.PowerUpsInventory.TryGetValue(inventoryKey, out int owned) ||
                    owned < quantity)
                {
                    return false;
                }

                int previousPoints = saveManager.CurrentData.TotalCurrency;
                long updatedPoints = (long)previousPoints + totalOffer;
                if (updatedPoints > int.MaxValue)
                    throw new InvalidOperationException("Trade would exceed the supported point balance.");

                saveManager.CurrentData.TotalCurrency = (int)updatedPoints;
                if (owned == quantity)
                    saveManager.CurrentData.PowerUpsInventory.Remove(inventoryKey);
                else
                    saveManager.CurrentData.PowerUpsInventory[inventoryKey] = owned - quantity;

                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    saveManager.CurrentData.PowerUpsInventory[inventoryKey] = owned;
                    GD.PushError($"[SS Alluvion] Could not persist trade of {item.Id}.");
                    return false;
                }

                EmitSignal(SignalName.PointsChanged, saveManager.CurrentData.TotalCurrency);
                EmitSignal(SignalName.TradeCompleted, item.Id, quantity, totalOffer);
                UpdateHubVisuals();
                RefreshHubInterface();
                GD.Print($"[SS Alluvion] Hub AI bought {quantity}x {item.DisplayName} for {totalOffer} points.");
                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public async Task<bool> SetAegisPaintColorAsync(AegisPaintColor color)
        {
            if (!Enum.IsDefined(color))
                throw new ArgumentOutOfRangeException(nameof(color));
            if (!await SaveCustomizationAsync(PaintInventoryPrefix, color.ToString()))
                return false;

            _aegisPaintColor = color;
            ApplyAegisCustomization();
            RefreshHubInterface();
            return true;
        }

        public async Task<bool> SetAegisDecalAsync(string decalId)
        {
            if (string.IsNullOrWhiteSpace(decalId) || decalId.Length > 32)
                throw new ArgumentException("Decal ID must contain between 1 and 32 characters.", nameof(decalId));
            foreach (char character in decalId)
            {
                if (!char.IsAsciiLetterOrDigit(character) && character != '_' && character != '-')
                    throw new ArgumentException("Decal ID may only contain letters, digits, '_' or '-'.", nameof(decalId));
            }

            string normalizedDecal = decalId.Trim();
            if (!await SaveCustomizationAsync(DecalInventoryPrefix, normalizedDecal))
                return false;

            _aegisDecal = normalizedDecal;
            ApplyAegisCustomization();
            RefreshHubInterface();
            return true;
        }

        public async Task<bool> SetAegisInkEffectAsync(AegisInkEffect effect)
        {
            if (!Enum.IsDefined(effect))
                throw new ArgumentOutOfRangeException(nameof(effect));
            if (!await SaveCustomizationAsync(InkInventoryPrefix, effect.ToString()))
                return false;

            _aegisInkEffect = effect;
            _inkPulseTime = 0.0f;
            ApplyAegisCustomization();
            RefreshHubInterface();
            return true;
        }

        public void UpdateHubVisuals()
        {
            if (_hubLights.Count == 0)
                return;

            int points = CurrentPoints;
            if (_hubPointsLabel is not null)
                _hubPointsLabel.Text = $"POINTS  {points:N0}";
            int visualTier = points > 1000 ? 2 : points > 500 ? 1 : 0;
            if (visualTier == _lastVisualTier)
                return;

            _lastVisualTier = visualTier;
            float energy = visualTier switch
            {
                2 => 1.6f,
                1 => 0.7f,
                _ => 0.12f
            };
            foreach (OmniLight3D light in _hubLights)
                light.LightEnergy = energy;

            GD.Print(visualTier switch
            {
                2 => "[SS Alluvion] Hub lights surge with stored energy.",
                1 => "[SS Alluvion] Hub systems are active.",
                _ => "[SS Alluvion] Hub is in low-power mode."
            });
            EmitSignal(SignalName.HubVisualTierChanged, visualTier);
        }

        public static async Task<bool> CreditPersistentWalletAsync(Node context, int amount)
        {
            ArgumentNullException.ThrowIfNull(context);
            ValidatePointAmount(amount);
            if (amount == 0)
                return true;

            await WalletLock.WaitAsync();
            try
            {
                SaveManager? saveManager = context.GetTree().Root.GetNodeOrNull<SaveManager>("SaveManager");
                if (saveManager is null)
                {
                    GD.PushError("[SS Alluvion] The SaveManager autoload is unavailable; Horde points were not deposited.");
                    return false;
                }

                int previousPoints = saveManager.CurrentData.TotalCurrency;
                long updatedPoints = (long)previousPoints + amount;
                if (updatedPoints > int.MaxValue)
                {
                    GD.PushError("[SS Alluvion] Persistent point balance would exceed its supported maximum.");
                    return false;
                }

                saveManager.CurrentData.TotalCurrency = (int)updatedPoints;
                if (!await saveManager.SaveGameAsync())
                {
                    saveManager.CurrentData.TotalCurrency = previousPoints;
                    GD.PushError($"[SS Alluvion] No se pudo depositar {amount} puntos en la cuenta persistente.");
                    return false;
                }

                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        public void EnterModule(HubModule module)
        {
            if (!Enum.IsDefined(module))
                throw new ArgumentOutOfRangeException(nameof(module));

            CurrentModule = module;
            GD.Print($"[SS Alluvion] Entering module: {module}");
            switch (module)
            {
                case HubModule.Hangar:
                    GD.Print("[SS Alluvion] Hangar: equip your AEGIS loadout.");
                    break;
                case HubModule.Shop:
                    GD.Print("[SS Alluvion] Shop: purchase upgrades with persistent points.");
                    break;
                case HubModule.Trade:
                    GD.Print("[SS Alluvion] Trade: exchange inventory items for points.");
                    break;
                case HubModule.Engineering:
                    GD.Print("[SS Alluvion] Engineering: craft mutagens and items.");
                    break;
            }
        }

        public void GoToModule(int index)
        {
            if (!Enum.IsDefined(typeof(HubModule), index))
                throw new ArgumentOutOfRangeException(nameof(index));

            EnterModule((HubModule)index);
        }

        public void ExitToMainMenu()
        {
            GD.Print("[SS Alluvion] Returning to main menu.");
            GetTree().ChangeSceneToFile("res://Scenes/UI/MainMenu.tscn");
        }

        private void BuildHubInterface()
        {
            CanvasLayer canvas = new();
            AddChild(canvas);
            PanelContainer panel = new()
            {
                Position = new Vector2(650.0f, 20.0f),
                Size = new Vector2(600.0f, 690.0f)
            };
            canvas.AddChild(panel);

            ScrollContainer scroll = new();
            panel.AddChild(scroll);
            VBoxContainer content = new()
            {
                CustomMinimumSize = new Vector2(560.0f, 0.0f)
            };
            content.AddThemeConstantOverride("separation", 8);
            scroll.AddChild(content);

            Label heading = new()
            {
                Text = "SS ALLUVION  //  AEGIS, SHOP & TRADE",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            heading.AddThemeColorOverride("font_color", new Color(0.36f, 0.95f, 0.79f));
            heading.AddThemeFontSizeOverride("font_size", 20);
            content.AddChild(heading);

            _hubPointsLabel = new Label { Text = $"POINTS  {CurrentPoints:N0}" };
            _hubPointsLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.7f, 0.31f));
            content.AddChild(_hubPointsLabel);

            Label customizationHeader = new() { Text = "A.E.G.I.S. CHASSIS" };
            customizationHeader.AddThemeFontSizeOverride("font_size", 17);
            content.AddChild(customizationHeader);
            AddCustomizationSelector(content, "PAINT", new[]
            {
                nameof(AegisPaintColor.Default),
                nameof(AegisPaintColor.BloodRed),
                nameof(AegisPaintColor.VoidBlack),
                nameof(AegisPaintColor.SparkWhite),
                nameof(AegisPaintColor.MetalfleshSilver)
            }, (int)_aegisPaintColor, SetPaintFromUiAsync);
            AddCustomizationSelector(content, "DECAL", new[] { "none", "alluvion", "warning", "void_mark" },
                0, SetDecalFromUiAsync, _aegisDecal);
            AddCustomizationSelector(content, "INK EFFECT", new[]
            {
                nameof(AegisInkEffect.None),
                nameof(AegisInkEffect.InkAura),
                nameof(AegisInkEffect.PulseInk)
            }, (int)_aegisInkEffect, SetInkFromUiAsync);

            Label shopHeader = new() { Text = "SHOP  //  RARITY COLORS" };
            shopHeader.AddThemeFontSizeOverride("font_size", 17);
            content.AddChild(shopHeader);
            foreach (HubShopItem item in ShopCatalog)
            {
                VBoxContainer itemCard = new();
                itemCard.AddThemeConstantOverride("separation", 3);
                content.AddChild(itemCard);

                Label itemTitle = new()
                {
                    Text = $"{item.DisplayName}  //  {item.Rarity.ToString().ToUpperInvariant()}  //  {item.Price} PTS",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                itemTitle.AddThemeColorOverride("font_color", item.Color);
                itemCard.AddChild(itemTitle);
                itemCard.AddChild(new Label
                {
                    Text = item.Description,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                });

                HBoxContainer actions = new();
                itemCard.AddChild(actions);
                Label quantityLabel = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                actions.AddChild(quantityLabel);
                Button purchaseButton = new() { Text = "BUY" };
                purchaseButton.Pressed += async () => await PurchaseShopItemFromUiAsync(item.Id);
                actions.AddChild(purchaseButton);
                Button sellButton = new()
                {
                    Text = $"SELL 1  (+{Math.Max(1, item.Price / 2)})"
                };
                sellButton.Pressed += async () => await TradeShopItemFromUiAsync(item.Id);
                actions.AddChild(sellButton);
                _shopUiRows.Add(new ShopUiRow(item.Id, quantityLabel, sellButton));
            }

            _hubStatusLabel = new Label
            {
                Text = "Hub systems online.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            _hubStatusLabel.AddThemeColorOverride("font_color", new Color(0.36f, 0.95f, 0.79f));
            content.AddChild(_hubStatusLabel);
            RefreshHubInterface();
        }

        private static void AddCustomizationSelector(
            VBoxContainer parent,
            string label,
            string[] values,
            int selectedIndex,
            Func<int, Task<bool>> onSelected,
            string? selectedValue = null)
        {
            HBoxContainer row = new();
            parent.AddChild(row);
            row.AddChild(new Label
            {
                Text = label,
                CustomMinimumSize = new Vector2(100.0f, 0.0f)
            });
            OptionButton selector = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            foreach (string value in values)
                selector.AddItem(value.Replace('_', ' ').ToUpperInvariant());

            if (selectedValue is not null)
            {
                int matchingIndex = Array.IndexOf(values, selectedValue);
                selector.Select(matchingIndex >= 0 ? matchingIndex : 0);
            }
            else
            {
                selector.Select(Mathf.Clamp(selectedIndex, 0, values.Length - 1));
            }

            selector.ItemSelected += async index =>
            {
                bool saved = await onSelected((int)index);
                if (!saved)
                    GD.PushWarning($"[SS Alluvion] Could not save the selected {label.ToLowerInvariant()}.");
            };
            row.AddChild(selector);
        }

        private Task<bool> SetPaintFromUiAsync(int selectedIndex) =>
            SetAegisPaintColorAsync((AegisPaintColor)selectedIndex);

        private Task<bool> SetDecalFromUiAsync(int selectedIndex)
        {
            string[] decals = { "none", "alluvion", "warning", "void_mark" };
            return SetAegisDecalAsync(decals[Mathf.Clamp(selectedIndex, 0, decals.Length - 1)]);
        }

        private Task<bool> SetInkFromUiAsync(int selectedIndex) =>
            SetAegisInkEffectAsync((AegisInkEffect)selectedIndex);

        private async Task PurchaseShopItemFromUiAsync(string itemId)
        {
            bool purchased = await PurchaseShopItemAsync(itemId);
            SetHubStatus(purchased
                ? $"Purchased {FindShopItem(itemId).DisplayName}."
                : "Purchase unavailable: check your points or inventory limit.");
        }

        private async Task TradeShopItemFromUiAsync(string itemId)
        {
            bool traded = await TradeWithHubAiAsync(itemId, 1);
            SetHubStatus(traded
                ? $"Traded {FindShopItem(itemId).DisplayName} to the Hub AI."
                : "Trade unavailable: no matching item in your inventory.");
        }

        private void RefreshHubInterface()
        {
            if (_hubPointsLabel is not null)
                _hubPointsLabel.Text = $"POINTS  {CurrentPoints:N0}";

            foreach (ShopUiRow row in _shopUiRows)
            {
                string inventoryKey = $"{ShopInventoryPrefix}{row.ItemId}";
                GetSaveManager().CurrentData.PowerUpsInventory.TryGetValue(inventoryKey, out int quantity);
                row.QuantityLabel.Text = $"OWNED  {quantity}";
                row.SellButton.Disabled = quantity <= 0;
            }
        }

        private void SetHubStatus(string message)
        {
            if (_hubStatusLabel is not null)
                _hubStatusLabel.Text = message;
        }

        private void BuildAegisPreview()
        {
            _aegisPreview = new Node3D
            {
                Name = "AegisCustomizationPreview",
                Position = new Vector3(-8.0f, 0.9f, 4.0f)
            };
            AddChild(_aegisPreview);

            _aegisPaintMaterial = new StandardMaterial3D
            {
                AlbedoColor = PaintColor(AegisPaintColor.Default),
                Metallic = 0.55f,
                Roughness = 0.38f
            };
            _aegisInkMaterial = new StandardMaterial3D
            {
                AlbedoColor = Colors.Black,
                EmissionEnabled = true,
                Emission = new Color(0.08f, 0.8f, 0.78f),
                Metallic = 0.2f,
                Roughness = 0.25f
            };

            AddAegisMesh("Chassis", new BoxMesh { Size = new Vector3(0.8f, 1.15f, 0.38f) },
                new Vector3(0.0f, 0.45f, 0.0f), _aegisPaintMaterial);
            AddAegisMesh("LeftShoulder", new BoxMesh { Size = new Vector3(0.42f, 0.38f, 0.42f) },
                new Vector3(-0.58f, 0.78f, 0.0f), _aegisPaintMaterial);
            AddAegisMesh("RightShoulder", new BoxMesh { Size = new Vector3(0.42f, 0.38f, 0.42f) },
                new Vector3(0.58f, 0.78f, 0.0f), _aegisPaintMaterial);
            AddAegisMesh("LeftLeg", new BoxMesh { Size = new Vector3(0.28f, 0.65f, 0.3f) },
                new Vector3(-0.22f, -0.48f, 0.0f), _aegisPaintMaterial);
            AddAegisMesh("RightLeg", new BoxMesh { Size = new Vector3(0.28f, 0.65f, 0.3f) },
                new Vector3(0.22f, -0.48f, 0.0f), _aegisPaintMaterial);

            for (int index = 0; index < 4; index++)
            {
                AddAegisMesh($"InkTrace{index}", new BoxMesh { Size = new Vector3(0.06f, 1.5f, 0.03f) },
                    new Vector3(-0.48f + index * 0.32f, 0.35f, 0.22f), _aegisInkMaterial);
            }

            MeshInstance3D core = AddAegisMesh("Core", new SphereMesh { Radius = 0.13f, Height = 0.26f },
                new Vector3(0.0f, 0.48f, 0.25f), _aegisInkMaterial);
            _aegisCoreLight = new OmniLight3D
            {
                Name = "AegisCoreLight",
                Position = core.Position,
                LightColor = new Color(0.1f, 0.9f, 0.82f),
                OmniRange = 2.8f,
                LightEnergy = 0.5f
            };
            _aegisPreview.AddChild(_aegisCoreLight);

            _aegisDecalLabel = new Label3D
            {
                Name = "AegisDecal",
                Position = new Vector3(0.0f, 0.9f, 0.25f),
                FontSize = 18,
                OutlineSize = 3,
                Modulate = Colors.White
            };
            _aegisPreview.AddChild(_aegisDecalLabel);
        }

        private MeshInstance3D AddAegisMesh(string name, Mesh mesh, Vector3 position, Material material)
        {
            MeshInstance3D instance = new()
            {
                Name = name,
                Mesh = mesh,
                Position = position,
                MaterialOverride = material
            };
            _aegisPreview!.AddChild(instance);
            return instance;
        }

        private void BuildHubLights()
        {
            Vector3[] positions =
            {
                new(-8.0f, 1.5f, 2.5f),
                new(-6.5f, 1.5f, 4.0f),
                new(-8.0f, 1.5f, 5.5f),
                new(-9.5f, 1.5f, 4.0f)
            };
            foreach (Vector3 position in positions)
            {
                OmniLight3D light = new()
                {
                    Name = $"HubPointLight{_hubLights.Count}",
                    Position = position,
                    LightColor = new Color(0.16f, 0.78f, 0.72f),
                    OmniRange = 5.0f,
                    LightEnergy = 0.12f
                };
                AddChild(light);
                _hubLights.Add(light);
            }
        }

        private void ApplyAegisCustomization()
        {
            if (_aegisPaintMaterial is null || _aegisInkMaterial is null ||
                _aegisCoreLight is null || _aegisDecalLabel is null)
            {
                return;
            }

            _aegisPaintMaterial.AlbedoColor = PaintColor(_aegisPaintColor);
            _aegisDecalLabel.Text = string.Equals(_aegisDecal, "none", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : _aegisDecal.ToUpperInvariant();
            bool inkEnabled = _aegisInkEffect != AegisInkEffect.None;
            _aegisInkMaterial.AlbedoColor = inkEnabled
                ? new Color(0.05f, 0.08f, 0.1f)
                : new Color(0.05f, 0.08f, 0.1f, 0.0f);
            _aegisInkMaterial.Transparency = inkEnabled
                ? BaseMaterial3D.TransparencyEnum.Disabled
                : BaseMaterial3D.TransparencyEnum.Alpha;
            _aegisInkMaterial.EmissionEnabled = inkEnabled;
            _aegisInkMaterial.Emission = _aegisInkEffect == AegisInkEffect.PulseInk
                ? new Color(0.85f, 0.14f, 0.78f)
                : new Color(0.08f, 0.8f, 0.78f);
            _aegisCoreLight.LightColor = _aegisInkEffect == AegisInkEffect.PulseInk
                ? new Color(0.85f, 0.14f, 0.78f)
                : new Color(0.1f, 0.9f, 0.82f);
            _aegisCoreLight.LightEnergy = inkEnabled ? 0.7f : 0.25f;
            EmitSignal(SignalName.AegisCustomizationChanged,
                (int)_aegisPaintColor, _aegisDecal, (int)_aegisInkEffect);
        }

        private async Task<bool> SaveCustomizationAsync(string prefix, string value)
        {
            await WalletLock.WaitAsync();
            try
            {
                SaveManager saveManager = GetSaveManager();
                Dictionary<string, int> previousSelection = new(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> entry in saveManager.CurrentData.PowerUpsInventory)
                {
                    if (entry.Key.StartsWith(prefix, StringComparison.Ordinal))
                        previousSelection.Add(entry.Key, entry.Value);
                }

                foreach (string key in previousSelection.Keys)
                    saveManager.CurrentData.PowerUpsInventory.Remove(key);
                saveManager.CurrentData.PowerUpsInventory[$"{prefix}{value}"] = 1;
                if (!await saveManager.SaveGameAsync())
                {
                    List<string> currentSelectionKeys = new();
                    foreach (string key in saveManager.CurrentData.PowerUpsInventory.Keys)
                    {
                        if (key.StartsWith(prefix, StringComparison.Ordinal))
                            currentSelectionKeys.Add(key);
                    }

                    foreach (string key in currentSelectionKeys)
                        saveManager.CurrentData.PowerUpsInventory.Remove(key);
                    foreach (KeyValuePair<string, int> entry in previousSelection)
                        saveManager.CurrentData.PowerUpsInventory[entry.Key] = entry.Value;
                    GD.PushError($"[SS Alluvion] Could not persist A.E.G.I.S. customization '{value}'.");
                    return false;
                }

                return true;
            }
            finally
            {
                WalletLock.Release();
            }
        }

        private TEnum ReadSavedEnum<TEnum>(string prefix, TEnum fallback)
            where TEnum : struct, Enum
        {
            foreach (KeyValuePair<string, int> entry in GetSaveManager().CurrentData.PowerUpsInventory)
            {
                if (!entry.Key.StartsWith(prefix, StringComparison.Ordinal) || entry.Value <= 0)
                    continue;

                string value = entry.Key[prefix.Length..];
                if (Enum.TryParse(value, ignoreCase: false, out TEnum parsed) && Enum.IsDefined(parsed))
                    return parsed;
                throw new InvalidOperationException($"Saved A.E.G.I.S. customization '{value}' is invalid.");
            }

            return fallback;
        }

        private string ReadSavedString(string prefix, string fallback)
        {
            foreach (KeyValuePair<string, int> entry in GetSaveManager().CurrentData.PowerUpsInventory)
            {
                if (entry.Key.StartsWith(prefix, StringComparison.Ordinal) && entry.Value > 0)
                    return entry.Key[prefix.Length..];
            }

            return fallback;
        }

        private static HubShopItem FindShopItem(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("Shop item ID cannot be empty.", nameof(itemId));

            foreach (HubShopItem item in ShopCatalog)
            {
                if (string.Equals(item.Id, itemId, StringComparison.Ordinal))
                    return item;
            }

            throw new ArgumentOutOfRangeException(nameof(itemId), itemId, "Unknown shop item.");
        }

        private static Color PaintColor(AegisPaintColor color) => color switch
        {
            AegisPaintColor.BloodRed => new Color(0.72f, 0.08f, 0.12f),
            AegisPaintColor.VoidBlack => new Color(0.035f, 0.045f, 0.07f),
            AegisPaintColor.SparkWhite => new Color(0.9f, 0.94f, 0.96f),
            AegisPaintColor.MetalfleshSilver => new Color(0.48f, 0.53f, 0.57f),
            _ => new Color(0.38f, 0.46f, 0.52f)
        };

        private static Color RarityColor(ShopItemRarity rarity) => rarity switch
        {
            ShopItemRarity.Rare => new Color(0.2f, 0.55f, 1.0f),
            ShopItemRarity.Epic => new Color(0.68f, 0.3f, 0.95f),
            ShopItemRarity.Legendary => new Color(1.0f, 0.62f, 0.12f),
            _ => new Color(0.72f, 0.76f, 0.78f)
        };

        private SaveManager GetSaveManager()
        {
            return GetTree().Root.GetNodeOrNull<SaveManager>("SaveManager")
                ?? throw new InvalidOperationException("The SaveManager autoload is unavailable.");
        }

        private static void ValidatePointAmount(int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount), "Point amount cannot be negative.");
        }
    }
}

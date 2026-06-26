using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Potions;

namespace CardPickerMod.CardPickerModCode;

public partial class CardPickerOverlay : CanvasLayer
{
    private enum PickerMode
    {
        Cards,
        Relics,
        Potions
    }

    private const int ItemsPerPage = 6;
    private const int GridColumns = 3;

    private const float GridWidth = 930f;
    private const float CellWidth = 280f;
    private const float CellHeight = 220f;
    private const float CellGapX = 18f;
    private const float CellGapY = 18f;
    private const float GridPaddingY = 14f;

    // 使用 Windows 常见中文界面字体，避免原游戏主题字体缺少个别汉字。
    private static readonly SystemFont StandardChineseFont = new()
    {
        FontNames = new string[]
        {
            "Microsoft YaHei UI",
            "Microsoft YaHei",
            "SimSun",
            "Arial Unicode MS"
        },
        AllowSystemFallback = true
    };

    private Panel _panel = null!;
    private LineEdit _searchBox = null!;
    private Label _selectedLabel = null!;
    private Label _pageLabel = null!;
    private Control _grid = null!;
    private Button _previousButton = null!;
    private Button _nextButton = null!;
    private Button _upgradeButton = null!;
    private Button _cardTabButton = null!;
    private Button _relicTabButton = null!;
    private Button _potionTabButton = null!;

    private bool _built;
    private int _page;
    private bool _showUpgradedCards;
    private PickerMode _mode = PickerMode.Cards;

    private bool _dragging;
    private Vector2 _dragOffset;

    public void BuildNow()
    {
        if (_built)
        {
            return;
        }

        _built = true;
        Layer = 1000;
        Name = "CardPickerOverlay";

        BuildPanel();
        _panel.Visible = true;

        OverlayBootstrap.Trace(
            "Card, relic and potion picker UI built"
        );
    }

    public void AfterAttached()
    {
        RefreshItems();
    }

    public void TogglePanel()
    {
        if (
            !_built ||
            _panel == null ||
            !GodotObject.IsInstanceValid(_panel)
        )
        {
            return;
        }

        _panel.Visible = !_panel.Visible;

        if (_panel.Visible)
        {
            RefreshItems();
        }

        OverlayBootstrap.Trace(
            "G pressed, panel visible = " + _panel.Visible
        );
    }

    public void UpdateDrag()
    {
        if (!_dragging)
        {
            return;
        }

        if (!Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _dragging = false;
            return;
        }

        Viewport viewport = GetViewport();

        if (viewport == null)
        {
            return;
        }

        Vector2 viewportSize = viewport.GetVisibleRect().Size;
        Vector2 newPosition =
            viewport.GetMousePosition() - _dragOffset;

        newPosition.X = Mathf.Clamp(
            newPosition.X,
            -_panel.Size.X + 220f,
            viewportSize.X - 220f
        );

        newPosition.Y = Mathf.Clamp(
            newPosition.Y,
            0f,
            Mathf.Max(0f, viewportSize.Y - 45f)
        );

        _panel.Position = newPosition;
    }

    private void BuildPanel()
    {
        _panel = new Panel();
        _panel.Position = new Vector2(40f, 40f);
        _panel.Size = new Vector2(990f, 720f);
        _panel.MouseFilter = Control.MouseFilterEnum.Stop;

        StyleBoxFlat panelStyle = new();
        panelStyle.BgColor =
            new Color(0.055f, 0.07f, 0.11f, 0.98f);
        panelStyle.BorderColor =
            new Color(0.9f, 0.75f, 0.25f, 1f);
        panelStyle.SetBorderWidthAll(2);
        panelStyle.CornerRadiusTopLeft = 8;
        panelStyle.CornerRadiusTopRight = 8;
        panelStyle.CornerRadiusBottomLeft = 8;
        panelStyle.CornerRadiusBottomRight = 8;

        _panel.AddThemeStyleboxOverride(
            "panel",
            panelStyle
        );

        AddChild(_panel);

        MarginContainer margin = new();
        margin.Position = new Vector2(14f, 14f);
        margin.Size = new Vector2(962f, 692f);
        _panel.AddChild(margin);

        VBoxContainer root = new();
        root.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;
        root.SizeFlagsVertical =
            Control.SizeFlags.ExpandFill;
        root.AddThemeConstantOverride(
            "separation",
            9
        );

        margin.AddChild(root);

        BuildHeader(root);
        BuildTabs(root);
        BuildSearchArea(root);
        BuildGrid(root);
        BuildFooter(root);

        ApplyStandardFontRecursively(_panel);
    }

    private void BuildHeader(VBoxContainer root)
    {
        HBoxContainer header = new();
        header.CustomMinimumSize =
            new Vector2(0f, 42f);
        header.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;
        header.AddThemeConstantOverride(
            "separation",
            8
        );
        root.AddChild(header);

        Panel dragArea = new();
        dragArea.CustomMinimumSize =
            new Vector2(0f, 42f);
        dragArea.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;
        dragArea.MouseFilter =
            Control.MouseFilterEnum.Stop;

        StyleBoxFlat dragStyle = new();
        dragStyle.BgColor =
            new Color(0.12f, 0.15f, 0.21f, 1f);
        dragStyle.CornerRadiusTopLeft = 6;
        dragStyle.CornerRadiusTopRight = 6;
        dragStyle.CornerRadiusBottomLeft = 6;
        dragStyle.CornerRadiusBottomRight = 6;

        dragArea.AddThemeStyleboxOverride(
            "panel",
            dragStyle
        );
        dragArea.GuiInput += OnDragAreaGuiInput;
        header.AddChild(dragArea);

        Label title = new();
        title.Text =
            "Card Picker Mod · 卡牌 / 遗物 / 药水选择器（按住标题栏拖动窗口）";
        title.Position = new Vector2(12f, 8f);
        title.Size = new Vector2(820f, 28f);
        title.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        title.AddThemeFontSizeOverride(
            "font_size",
            20
        );
        title.AddThemeColorOverride(
            "font_color",
            new Color(1f, 0.86f, 0.35f, 1f)
        );
        dragArea.AddChild(title);

        Button closeButton = new();
        closeButton.Text = "关闭";
        closeButton.CustomMinimumSize =
            new Vector2(82f, 42f);
        closeButton.Pressed += () =>
        {
            _panel.Visible = false;
            OverlayBootstrap.Trace(
                "Close button pressed"
            );
        };
        header.AddChild(closeButton);
    }

    private void BuildTabs(VBoxContainer root)
    {
        HBoxContainer tabs = new();
        tabs.CustomMinimumSize =
            new Vector2(0f, 38f);

        tabs.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;

        tabs.AddThemeConstantOverride(
            "separation",
            8
        );

        root.AddChild(tabs);

        _cardTabButton = CreateTabButton(
            "卡牌",
            PickerMode.Cards
        );

        tabs.AddChild(_cardTabButton);

        _relicTabButton = CreateTabButton(
            "遗物",
            PickerMode.Relics
        );

        tabs.AddChild(_relicTabButton);

        _potionTabButton = CreateTabButton(
            "药水",
            PickerMode.Potions
        );

        tabs.AddChild(_potionTabButton);
    }

    private Button CreateTabButton(
        string title,
        PickerMode mode
    )
    {
        Button button = new();
        button.Text = title;

        button.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;

        button.CustomMinimumSize =
            new Vector2(0f, 38f);

        button.FocusMode =
            Control.FocusModeEnum.None;

        button.Pressed += () => SelectMode(mode);

        return button;
    }

    private void BuildSearchArea(VBoxContainer root)
    {
        _selectedLabel = new Label();
        _selectedLabel.AddThemeFontSizeOverride(
            "font_size",
            16
        );
        _selectedLabel.AddThemeColorOverride(
            "font_color",
            new Color(0.7f, 0.9f, 1f, 1f)
        );
        root.AddChild(_selectedLabel);

        _searchBox = new LineEdit();
        _searchBox.AddThemeFontSizeOverride(
            "font_size",
            17
        );
        _searchBox.TextChanged += _ =>
        {
            _page = 0;
            RefreshItems();
        };
        root.AddChild(_searchBox);
    }

    private void BuildGrid(VBoxContainer root)
    {
        ScrollContainer scroll = new();
        scroll.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;
        scroll.SizeFlagsVertical =
            Control.SizeFlags.ExpandFill;
        scroll.HorizontalScrollMode =
            ScrollContainer.ScrollMode.Disabled;
        root.AddChild(scroll);

        _grid = new Control();
        _grid.CustomMinimumSize =
            new Vector2(GridWidth, 480f);
        _grid.Size =
            new Vector2(GridWidth, 480f);
        scroll.AddChild(_grid);
    }

    private void BuildFooter(VBoxContainer root)
    {
        HBoxContainer footer = new();
        footer.CustomMinimumSize =
            new Vector2(0f, 38f);
        footer.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;
        footer.AddThemeConstantOverride(
            "separation",
            10
        );
        root.AddChild(footer);

        _previousButton = new Button();
        _previousButton.Text = "上一页";
        _previousButton.CustomMinimumSize =
            new Vector2(90f, 38f);
        _previousButton.Pressed += () =>
        {
            if (_page <= 0)
            {
                return;
            }

            _page--;
            RefreshItems();
        };
        footer.AddChild(_previousButton);

        _pageLabel = new Label();
        _pageLabel.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;
        _pageLabel.HorizontalAlignment =
            HorizontalAlignment.Center;
        _pageLabel.VerticalAlignment =
            VerticalAlignment.Center;
        _pageLabel.AddThemeFontSizeOverride(
            "font_size",
            15
        );
        footer.AddChild(_pageLabel);

        _nextButton = new Button();
        _nextButton.Text = "下一页";
        _nextButton.CustomMinimumSize =
            new Vector2(90f, 38f);
        _nextButton.Pressed += () =>
        {
            _page++;
            RefreshItems();
        };
        footer.AddChild(_nextButton);

        _upgradeButton = new Button();
        _upgradeButton.CustomMinimumSize =
            new Vector2(150f, 38f);
        _upgradeButton.Pressed += ToggleUpgradeMode;
        footer.AddChild(_upgradeButton);

        UpdateModeControls();
    }

    private void SelectMode(PickerMode mode)
    {
        if (_mode == mode)
        {
            return;
        }

        _mode = mode;
        _page = 0;

        bool hadSearch =
            !string.IsNullOrWhiteSpace(_searchBox.Text);

        UpdateModeControls();

        if (hadSearch)
        {
            _searchBox.Text = "";
        }
        else
        {
            RefreshItems();
        }

        OverlayBootstrap.Trace(
            "Picker mode selected directly: " + _mode
        );
    }

    private void ToggleUpgradeMode()
    {
        if (_mode != PickerMode.Cards)
        {
            return;
        }

        _showUpgradedCards = !_showUpgradedCards;
        UpdateModeControls();
        RefreshItems();

        OverlayBootstrap.Trace(
            "Upgrade card display mode: " +
            _showUpgradedCards
        );
    }

    private void UpdateModeControls()
    {
        bool cardMode = _mode == PickerMode.Cards;

        UpdateTabButton(
            _cardTabButton,
            "卡牌",
            _mode == PickerMode.Cards
        );

        UpdateTabButton(
            _relicTabButton,
            "遗物",
            _mode == PickerMode.Relics
        );

        UpdateTabButton(
            _potionTabButton,
            "药水",
            _mode == PickerMode.Potions
        );

        if (_upgradeButton != null)
        {
            _upgradeButton.Visible = cardMode;

            if (_showUpgradedCards)
            {
                _upgradeButton.Text = "显示普通卡牌";
                _upgradeButton.AddThemeColorOverride(
                    "font_color",
                    new Color(0.45f, 1f, 0.55f, 1f)
                );
            }
            else
            {
                _upgradeButton.Text = "显示升级卡牌";
                _upgradeButton.AddThemeColorOverride(
                    "font_color",
                    new Color(0.85f, 0.9f, 1f, 1f)
                );
            }
        }

        if (_searchBox != null)
        {
            _searchBox.PlaceholderText = _mode switch
            {
                PickerMode.Cards => "搜索卡牌名称或内部 ID",
                PickerMode.Relics => "搜索遗物名称或内部 ID",
                _ => "搜索药水名称或内部 ID"
            };
        }
    }

    private void UpdateTabButton(
        Button button,
        string title,
        bool selected
    )
    {
        if (button == null)
        {
            return;
        }

        button.Text = selected
            ? "● " + title
            : title;

        button.AddThemeStyleboxOverride(
            "normal",
            CreateTabStyle(selected, false)
        );

        button.AddThemeStyleboxOverride(
            "hover",
            CreateTabStyle(selected, true)
        );

        button.AddThemeStyleboxOverride(
            "pressed",
            CreateTabStyle(selected, true)
        );

        button.AddThemeColorOverride(
            "font_color",
            selected
                ? new Color(1f, 0.86f, 0.35f, 1f)
                : new Color(0.78f, 0.84f, 0.95f, 1f)
        );
    }

    private StyleBoxFlat CreateTabStyle(
        bool selected,
        bool hovered
    )
    {
        StyleBoxFlat style = new();

        style.BgColor = selected
            ? new Color(0.20f, 0.26f, 0.36f, 1f)
            : hovered
                ? new Color(0.17f, 0.21f, 0.30f, 1f)
                : new Color(0.10f, 0.13f, 0.19f, 1f);

        style.BorderColor = selected
            ? new Color(0.9f, 0.75f, 0.25f, 1f)
            : new Color(0.40f, 0.48f, 0.62f, 1f);

        style.SetBorderWidthAll(selected ? 2 : 1);

        style.CornerRadiusTopLeft = 6;
        style.CornerRadiusTopRight = 6;
        style.CornerRadiusBottomLeft = 6;
        style.CornerRadiusBottomRight = 6;

        return style;
    }

    private static void ApplyStandardFontRecursively(Node node)
    {
        if (node is Label || node is Button || node is LineEdit)
        {
            ((Control)node).AddThemeFontOverride(
                "font",
                StandardChineseFont
            );
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyStandardFontRecursively(child);
        }
    }

    private void OnDragAreaGuiInput(InputEvent inputEvent)
    {
        if (inputEvent is not InputEventMouseButton mouseEvent)
        {
            return;
        }

        if (mouseEvent.ButtonIndex != MouseButton.Left)
        {
            return;
        }

        if (!mouseEvent.Pressed)
        {
            _dragging = false;
            return;
        }

        _dragging = true;
        _dragOffset =
            GetViewport().GetMousePosition() -
            _panel.Position;
    }

    private void RefreshItems()
    {
        if (
            !_built ||
            _grid == null ||
            !GodotObject.IsInstanceValid(_grid)
        )
        {
            return;
        }

        UpdateModeControls();
        UpdateSelectedLabel();
        ClearGrid();

        try
        {
            string search =
                _searchBox.Text.Trim().ToLowerInvariant();

            switch (_mode)
            {
                case PickerMode.Cards:
                    RefreshCards(search);
                    break;
                case PickerMode.Relics:
                    RefreshRelics(search);
                    break;
                case PickerMode.Potions:
                    RefreshPotions(search);
                    break;
            }
        }
        catch (Exception e)
        {
            ShowGridMessage(
                "读取内容失败：" + e.Message
            );

            OverlayBootstrap.Trace(
                "Picker grid error: " + e
            );
        }

        ApplyStandardFontRecursively(_panel);
    }

    private void RefreshCards(string search)
    {
        List<CardModel> cards = ModelDb.AllCards
            .Where(card =>
            {
                string title =
                    card.Title ?? card.Id.Entry;

                return string.IsNullOrEmpty(search) ||
                       title.ToLowerInvariant().Contains(search) ||
                       card.Id.Entry.ToLowerInvariant().Contains(search);
            })
            .OrderBy(card => card.Title ?? card.Id.Entry)
            .ToList();

        if (!PreparePagination(cards.Count, "张"))
        {
            ShowGridMessage(
                "没有找到符合搜索条件的卡牌。"
            );

            return;
        }

        int start = _page * ItemsPerPage;
        int end = Math.Min(
            start + ItemsPerPage,
            cards.Count
        );

        int shownCount = end - start;
        ResizeGridForItems(shownCount);

        for (int i = start; i < end; i++)
        {
            AddCardCell(
                cards[i],
                i - start,
                shownCount
            );
        }
    }

    private void RefreshRelics(string search)
    {
        List<RelicModel> relics = RelicPickerCatalog
            .GetAllRelics()
            .Where(relic =>
            {
                string title =
                    RelicPickerCatalog.GetTitle(relic);

                return string.IsNullOrEmpty(search) ||
                       title.ToLowerInvariant().Contains(search) ||
                       relic.Id.Entry.ToLowerInvariant().Contains(search);
            })
            .OrderBy(
                RelicPickerCatalog.GetTitle,
                StringComparer.OrdinalIgnoreCase
            )
            .ToList();

        if (!PreparePagination(relics.Count, "件"))
        {
            ShowGridMessage(
                "没有找到符合搜索条件的遗物。"
            );

            return;
        }

        int start = _page * ItemsPerPage;
        int end = Math.Min(
            start + ItemsPerPage,
            relics.Count
        );

        int shownCount = end - start;
        ResizeGridForItems(shownCount);

        for (int i = start; i < end; i++)
        {
            AddRelicCell(
                relics[i],
                i - start,
                shownCount
            );
        }
    }

    private void RefreshPotions(string search)
    {
        List<PotionModel> potions = PotionPickerCatalog
            .GetAllPotions()
            .Where(potion =>
            {
                string title =
                    PotionPickerCatalog.GetTitle(potion);

                return string.IsNullOrEmpty(search) ||
                       title.ToLowerInvariant().Contains(search) ||
                       potion.Id.Entry.ToLowerInvariant().Contains(search);
            })
            .OrderBy(
                PotionPickerCatalog.GetTitle,
                StringComparer.OrdinalIgnoreCase
            )
            .ToList();

        if (!PreparePagination(potions.Count, "瓶"))
        {
            ShowGridMessage(
                "没有找到符合搜索条件的药水。请确认已进入正式运行。"
            );

            return;
        }

        int start = _page * ItemsPerPage;
        int end = Math.Min(
            start + ItemsPerPage,
            potions.Count
        );

        int shownCount = end - start;
        ResizeGridForItems(shownCount);

        for (int i = start; i < end; i++)
        {
            AddPotionCell(
                potions[i],
                i - start,
                shownCount
            );
        }
    }

    private bool PreparePagination(
        int itemCount,
        string unit
    )
    {
        int totalPages = Math.Max(
            1,
            (itemCount + ItemsPerPage - 1) /
            ItemsPerPage
        );

        _page = Mathf.Clamp(
            _page,
            0,
            totalPages - 1
        );

        _previousButton.Disabled = _page <= 0;
        _nextButton.Disabled = _page >= totalPages - 1;

        _pageLabel.Text =
            $"第 {_page + 1} / {totalPages} 页 · 共 {itemCount} {unit}";

        return itemCount > 0;
    }

    private void ResizeGridForItems(int shownCount)
    {
        int rows = Math.Max(
            1,
            (shownCount + GridColumns - 1) /
            GridColumns
        );

        float gridHeight =
            GridPaddingY * 2f +
            rows * CellHeight +
            (rows - 1) * CellGapY;

        _grid.CustomMinimumSize =
            new Vector2(GridWidth, gridHeight);

        _grid.Size =
            new Vector2(GridWidth, gridHeight);
    }

    private Vector2 GetCellPosition(
        int indexInPage,
        int shownCount
    )
    {
        int column = indexInPage % GridColumns;
        int row = indexInPage / GridColumns;

        int itemsInThisRow = Math.Min(
            GridColumns,
            shownCount - row * GridColumns
        );

        float rowWidth =
            itemsInThisRow * CellWidth +
            (itemsInThisRow - 1) * CellGapX;

        float rowStartX =
            (GridWidth - rowWidth) * 0.5f;

        return new Vector2(
            rowStartX + column * (CellWidth + CellGapX),
            GridPaddingY + row * (CellHeight + CellGapY)
        );
    }

    private Panel CreateCell(
        int indexInPage,
        int shownCount,
        bool showUpgrade
    )
    {
        Panel cell = new();
        cell.Position = GetCellPosition(
            indexInPage,
            shownCount
        );
        cell.Size =
            new Vector2(CellWidth, CellHeight);
        cell.MouseFilter =
            Control.MouseFilterEnum.Pass;
        cell.AddThemeStyleboxOverride(
            "panel",
            CreateItemStyle(showUpgrade)
        );

        _grid.AddChild(cell);
        return cell;
    }

    private void AddCardCell(
        CardModel cardModel,
        int indexInPage,
        int shownCount
    )
    {
        bool showUpgrade =
            _showUpgradedCards &&
            cardModel.IsUpgradable;

        Panel cell = CreateCell(
            indexInPage,
            shownCount,
            showUpgrade
        );

        AddTitle(
            cell,
            showUpgrade
                ? (cardModel.Title ?? cardModel.Id.Entry) + " +"
                : cardModel.Title ?? cardModel.Id.Entry,
            showUpgrade
                ? new Color(0.45f, 1f, 0.55f, 1f)
                : new Color(1f, 0.87f, 0.4f, 1f)
        );

        AddTexture(
            cell,
            cardModel.Portrait,
            new Vector2(8f, 38f),
            new Vector2(CellWidth - 16f, 132f)
        );

        string modeText = showUpgrade
            ? "升级版奖励"
            : "普通版奖励";

        AddInfo(
            cell,
            $"{cardModel.Type} · {cardModel.Rarity} · {modeText}\n" +
            cardModel.Id.Entry
        );

        AddClickLayer(
            cell,
            () => SelectCard(cardModel)
        );

        if (showUpgrade)
        {
            AddUpgradeBadge(cell);
        }

        if (
            CardPickerState.SelectedCardId ==
            cardModel.Id.Entry
        )
        {
            AddSelectedBorder(
                cell,
                CardPickerState.SelectedCardUpgraded
            );
        }
    }

    private void AddRelicCell(
        RelicModel relicModel,
        int indexInPage,
        int shownCount
    )
    {
        Panel cell = CreateCell(
            indexInPage,
            shownCount,
            false
        );

        AddTitle(
            cell,
            RelicPickerCatalog.GetTitle(relicModel),
            new Color(1f, 0.87f, 0.4f, 1f)
        );

        AddTexture(
            cell,
            relicModel.BigIcon,
            new Vector2(80f, 40f),
            new Vector2(120f, 120f)
        );

        AddInfo(
            cell,
            $"遗物 · {relicModel.Rarity}\n" +
            relicModel.Id.Entry
        );

        AddClickLayer(
            cell,
            () => SelectRelic(relicModel)
        );

        if (
            CardPickerState.SelectedRelicId ==
            relicModel.Id.Entry
        )
        {
            AddSelectedBorder(cell, false);
        }
    }

    private void AddPotionCell(
        PotionModel potionModel,
        int indexInPage,
        int shownCount
    )
    {
        Panel cell = CreateCell(
            indexInPage,
            shownCount,
            false
        );

        AddTitle(
            cell,
            PotionPickerCatalog.GetTitle(potionModel),
            new Color(1f, 0.87f, 0.4f, 1f)
        );

        AddPotionVisual(cell, potionModel);

        AddInfo(
            cell,
            $"药水 · {potionModel.Rarity}\n" +
            potionModel.Id.Entry
        );

        AddClickLayer(
            cell,
            () => SelectPotion(potionModel)
        );

        if (
            CardPickerState.SelectedPotionId ==
            potionModel.Id.Entry
        )
        {
            AddSelectedBorder(cell, false);
        }
    }

    private void AddPotionVisual(
        Panel cell,
        PotionModel potionModel
    )
    {
        try
        {
            CenterContainer holder = new();
            holder.Position = new Vector2(55f, 38f);
            holder.Size = new Vector2(170f, 132f);
            holder.MouseFilter =
                Control.MouseFilterEnum.Ignore;

            cell.AddChild(holder);

            // 与游戏原版奖励页相同，直接创建 NPotion 节点。
            // 不再从 PotionModel 上猜测某个纹理字段。
            Control potionVisual = NPotion.Create(potionModel);

            potionVisual.MouseFilter =
                Control.MouseFilterEnum.Ignore;

            potionVisual.Scale =
                new Vector2(0.82f, 0.82f);

            holder.AddChild(potionVisual);
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Potion visual creation error: " + e
            );

            AddPotionVisualFallback(cell, potionModel);
        }
    }

    private void AddPotionVisualFallback(
        Panel cell,
        PotionModel potionModel
    )
    {
        Texture2D? icon =
            PotionPickerCatalog.TryGetIcon(potionModel);

        if (icon != null)
        {
            AddTexture(
                cell,
                icon,
                new Vector2(80f, 40f),
                new Vector2(120f, 120f)
            );

            return;
        }

        Label fallback = new();
        fallback.Text = "药水";
        fallback.Position = new Vector2(10f, 68f);
        fallback.Size = new Vector2(
            CellWidth - 20f,
            56f
        );
        fallback.HorizontalAlignment =
            HorizontalAlignment.Center;
        fallback.VerticalAlignment =
            VerticalAlignment.Center;
        fallback.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        fallback.AddThemeFontSizeOverride(
            "font_size",
            28
        );
        fallback.AddThemeColorOverride(
            "font_color",
            new Color(0.55f, 0.8f, 1f, 1f)
        );
        cell.AddChild(fallback);
    }

    private StyleBoxFlat CreateItemStyle(bool showUpgrade)
    {
        StyleBoxFlat style = new();
        style.BgColor =
            new Color(0.12f, 0.14f, 0.19f, 1f);

        style.BorderColor = showUpgrade
            ? new Color(0.35f, 1f, 0.5f, 1f)
            : new Color(0.55f, 0.6f, 0.7f, 1f);

        style.SetBorderWidthAll(2);
        style.CornerRadiusTopLeft = 8;
        style.CornerRadiusTopRight = 8;
        style.CornerRadiusBottomLeft = 8;
        style.CornerRadiusBottomRight = 8;

        return style;
    }

    private void AddTitle(
        Panel cell,
        string text,
        Color color
    )
    {
        Label title = new();
        title.Text = text;
        title.Position = new Vector2(8f, 6f);
        title.Size = new Vector2(
            CellWidth - 16f,
            28f
        );
        title.HorizontalAlignment =
            HorizontalAlignment.Center;
        title.VerticalAlignment =
            VerticalAlignment.Center;
        title.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        title.ClipText = true;
        title.AddThemeFontSizeOverride(
            "font_size",
            19
        );
        title.AddThemeColorOverride(
            "font_color",
            color
        );
        cell.AddChild(title);
    }

    private void AddTexture(
        Panel cell,
        Texture2D? texture,
        Vector2 position,
        Vector2 size
    )
    {
        if (texture == null)
        {
            return;
        }

        TextureRect textureRect = new();
        textureRect.Position = position;
        textureRect.Size = size;
        textureRect.Texture = texture;
        textureRect.ExpandMode =
            TextureRect.ExpandModeEnum.IgnoreSize;
        textureRect.StretchMode =
            TextureRect.StretchModeEnum.KeepAspectCentered;
        textureRect.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        cell.AddChild(textureRect);
    }

    private void AddInfo(Panel cell, string text)
    {
        Label info = new();
        info.Text = text;
        info.Position = new Vector2(10f, 174f);
        info.Size = new Vector2(
            CellWidth - 20f,
            38f
        );
        info.HorizontalAlignment =
            HorizontalAlignment.Center;
        info.VerticalAlignment =
            VerticalAlignment.Center;
        info.AutowrapMode =
            TextServer.AutowrapMode.WordSmart;
        info.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        info.AddThemeFontSizeOverride(
            "font_size",
            13
        );
        info.AddThemeColorOverride(
            "font_color",
            new Color(0.75f, 0.83f, 0.95f, 1f)
        );
        cell.AddChild(info);
    }

    private void AddClickLayer(
        Panel cell,
        Action onPressed
    )
    {
        Button clickLayer = new();
        clickLayer.Position = Vector2.Zero;
        clickLayer.Size = cell.Size;
        clickLayer.Text = "";
        clickLayer.Flat = true;
        clickLayer.FocusMode =
            Control.FocusModeEnum.None;
        clickLayer.MouseFilter =
            Control.MouseFilterEnum.Stop;
        clickLayer.ZIndex = 10;

        StyleBoxEmpty emptyStyle = new();
        clickLayer.AddThemeStyleboxOverride(
            "normal",
            emptyStyle
        );
        clickLayer.AddThemeStyleboxOverride(
            "hover",
            emptyStyle
        );
        clickLayer.AddThemeStyleboxOverride(
            "pressed",
            emptyStyle
        );
        clickLayer.AddThemeStyleboxOverride(
            "focus",
            emptyStyle
        );

        clickLayer.Pressed += onPressed;
        cell.AddChild(clickLayer);
    }

    private void AddUpgradeBadge(Panel cell)
    {
        Label badge = new();
        badge.Text = "升级版 +";
        badge.Position = new Vector2(184f, 8f);
        badge.Size = new Vector2(86f, 24f);
        badge.HorizontalAlignment =
            HorizontalAlignment.Center;
        badge.VerticalAlignment =
            VerticalAlignment.Center;
        badge.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        badge.ZIndex = 20;
        badge.AddThemeFontSizeOverride(
            "font_size",
            13
        );
        badge.AddThemeColorOverride(
            "font_color",
            new Color(0.35f, 1f, 0.5f, 1f)
        );
        cell.AddChild(badge);
    }

    private void AddSelectedBorder(
        Panel cell,
        bool selectedUpgraded
    )
    {
        Panel border = new();
        border.Position = new Vector2(-3f, -3f);
        border.Size = new Vector2(
            CellWidth + 6f,
            CellHeight + 6f
        );
        border.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        border.ZIndex = 30;

        StyleBoxFlat borderStyle = new();
        borderStyle.BgColor =
            new Color(0f, 0f, 0f, 0f);
        borderStyle.BorderColor =
            new Color(0.25f, 0.65f, 1f, 1f);
        borderStyle.SetBorderWidthAll(4);
        borderStyle.CornerRadiusTopLeft = 8;
        borderStyle.CornerRadiusTopRight = 8;
        borderStyle.CornerRadiusBottomLeft = 8;
        borderStyle.CornerRadiusBottomRight = 8;
        border.AddThemeStyleboxOverride(
            "panel",
            borderStyle
        );
        cell.AddChild(border);

        Label badge = new();
        badge.Text = selectedUpgraded
            ? "已标记 +"
            : "已标记";
        badge.Position = new Vector2(10f, 10f);
        badge.Size = new Vector2(92f, 26f);
        badge.HorizontalAlignment =
            HorizontalAlignment.Center;
        badge.VerticalAlignment =
            VerticalAlignment.Center;
        badge.MouseFilter =
            Control.MouseFilterEnum.Ignore;
        badge.ZIndex = 31;
        badge.AddThemeFontSizeOverride(
            "font_size",
            15
        );
        badge.AddThemeColorOverride(
            "font_color",
            new Color(0.35f, 0.75f, 1f, 1f)
        );
        cell.AddChild(badge);
    }

    private void SelectCard(CardModel cardModel)
    {
        bool selectedUpgraded =
            _showUpgradedCards &&
            cardModel.IsUpgradable;

        bool isAlreadySelected =
            CardPickerState.SelectedCardId == cardModel.Id.Entry &&
            CardPickerState.SelectedCardUpgraded == selectedUpgraded;

        if (isAlreadySelected)
        {
            CardPickerState.ClearCard();

            OverlayBootstrap.Trace(
                "Selected card cleared by clicking it again: " +
                cardModel.Id.Entry
            );

            RefreshItems();
            return;
        }

        CardPickerState.SelectedCardId =
            cardModel.Id.Entry;

        CardPickerState.SelectedCardTitle =
            cardModel.Title ?? cardModel.Id.Entry;

        CardPickerState.SelectedCardUpgraded =
            selectedUpgraded;

        OverlayBootstrap.Trace(
            "Selected card: " +
            cardModel.Id.Entry +
            ", upgraded=" +
            selectedUpgraded
        );

        RefreshItems();
    }

    private void SelectRelic(RelicModel relicModel)
    {
        if (CardPickerState.SelectedRelicId == relicModel.Id.Entry)
        {
            CardPickerState.ClearRelic();

            OverlayBootstrap.Trace(
                "Selected relic cleared by clicking it again: " +
                relicModel.Id.Entry
            );

            RefreshItems();
            return;
        }

        CardPickerState.SelectedRelicId =
            relicModel.Id.Entry;

        CardPickerState.SelectedRelicTitle =
            RelicPickerCatalog.GetTitle(relicModel);

        OverlayBootstrap.Trace(
            "Selected relic: " +
            relicModel.Id.Entry
        );

        RefreshItems();
    }

    private void SelectPotion(PotionModel potionModel)
    {
        if (CardPickerState.SelectedPotionId == potionModel.Id.Entry)
        {
            CardPickerState.ClearPotion();

            OverlayBootstrap.Trace(
                "Selected potion cleared by clicking it again: " +
                potionModel.Id.Entry
            );

            RefreshItems();
            return;
        }

        CardPickerState.SelectedPotionId =
            potionModel.Id.Entry;

        CardPickerState.SelectedPotionTitle =
            PotionPickerCatalog.GetTitle(potionModel);

        OverlayBootstrap.Trace(
            "Selected potion: " +
            potionModel.Id.Entry
        );

        RefreshItems();
    }

    private void UpdateSelectedLabel()
    {
        switch (_mode)
        {
            case PickerMode.Cards:
                UpdateCardSelectedLabel();
                break;

            case PickerMode.Relics:
                UpdateRelicSelectedLabel();
                break;

            case PickerMode.Potions:
                UpdatePotionSelectedLabel();
                break;
        }
    }

    private void UpdateCardSelectedLabel()
    {
        if (string.IsNullOrEmpty(CardPickerState.SelectedCardId))
        {
            string modeText = _showUpgradedCards
                ? "升级卡牌模式"
                : "普通卡牌模式";

            _selectedLabel.Text =
                "当前未标记卡牌：点击卡牌即可标记。 · " +
                modeText;

            return;
        }

        string rewardType =
            CardPickerState.SelectedCardUpgraded
                ? "升级版目标"
                : "普通版目标";

        _selectedLabel.Text =
            "当前标记卡牌： " +
            CardPickerState.SelectedCardTitle +
            " [" +
            CardPickerState.SelectedCardId +
            "] · " +
            rewardType +
            " · 再点一次同一目标可取消标记。";
    }

    private void UpdateRelicSelectedLabel()
    {
        if (string.IsNullOrEmpty(CardPickerState.SelectedRelicId))
        {
            _selectedLabel.Text =
                "当前未标记遗物：点击遗物即可标记。宝箱永远不受影响。";

            return;
        }

        _selectedLabel.Text =
            "当前标记遗物： " +
            CardPickerState.SelectedRelicTitle +
            " [" +
            CardPickerState.SelectedRelicId +
            "] · 再点一次同一目标可取消标记。";
    }

    private void UpdatePotionSelectedLabel()
    {
        if (string.IsNullOrEmpty(CardPickerState.SelectedPotionId))
        {
            _selectedLabel.Text =
                "当前未标记药水：点击药水即可标记。事件药水永远不受影响。";

            return;
        }

        _selectedLabel.Text =
            "当前标记药水： " +
            CardPickerState.SelectedPotionTitle +
            " [" +
            CardPickerState.SelectedPotionId +
            "] · 再点一次同一目标可取消标记。";
    }

    private void ShowGridMessage(string text)
    {
        _grid.CustomMinimumSize =
            new Vector2(GridWidth, 480f);
        _grid.Size =
            new Vector2(GridWidth, 480f);

        Label message = new();
        message.Text = text;
        message.Position = new Vector2(20f, 20f);
        message.Size = new Vector2(
            GridWidth - 40f,
            80f
        );
        message.HorizontalAlignment =
            HorizontalAlignment.Center;
        message.AddThemeFontSizeOverride(
            "font_size",
            18
        );
        message.AddThemeColorOverride(
            "font_color",
            new Color(1f, 0.55f, 0.55f, 1f)
        );
        _grid.AddChild(message);
    }

    private void ClearGrid()
    {
        foreach (Node child in _grid.GetChildren())
        {
            _grid.RemoveChild(child);
            child.QueueFree();
        }
    }
}

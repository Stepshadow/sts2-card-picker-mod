using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Models;

namespace CardPickerMod.CardPickerModCode;

public partial class CardPickerOverlay : CanvasLayer
{
    private enum PickerMode
    {
        Cards,
        Relics
    }

    private const int CardsPerPage = 6;
    private const int GridColumns = 3;

    private const float GridWidth = 930f;

    private const float CardWidth = 280f;
    private const float CardHeight = 220f;

    private const float CardGapX = 18f;
    private const float CardGapY = 18f;

    private const float GridPaddingY = 14f;

    private Panel _panel = null!;
    private LineEdit _searchBox = null!;
    private Label _selectedLabel = null!;
    private Label _pageLabel = null!;
    private Control _cardGrid = null!;
    private Button _previousButton = null!;
    private Button _nextButton = null!;
    private Button _upgradeButton = null!;
    private Button _modeButton = null!;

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
            "Card and relic picker UI built"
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
        BuildSearchArea(root);
        BuildCardGrid(root);
        BuildFooter(root);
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
            "Card Picker Mod · 卡牌 / 遗物选择器（拖动此处移动窗口）";

        title.Position = new Vector2(12f, 8f);
        title.Size = new Vector2(660f, 28f);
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

        Button clearButton = new();
        clearButton.Text = "清除当前标记";
        clearButton.CustomMinimumSize =
            new Vector2(122f, 42f);

        clearButton.Pressed += ClearCurrentSelection;

        header.AddChild(clearButton);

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

    private void BuildCardGrid(VBoxContainer root)
    {
        ScrollContainer scroll = new();

        scroll.SizeFlagsHorizontal =
            Control.SizeFlags.ExpandFill;

        scroll.SizeFlagsVertical =
            Control.SizeFlags.ExpandFill;

        scroll.HorizontalScrollMode =
            ScrollContainer.ScrollMode.Disabled;

        root.AddChild(scroll);

        _cardGrid = new Control();

        _cardGrid.CustomMinimumSize =
            new Vector2(GridWidth, 480f);

        _cardGrid.Size =
            new Vector2(GridWidth, 480f);

        scroll.AddChild(_cardGrid);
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

        _modeButton = new Button();
        _modeButton.CustomMinimumSize =
            new Vector2(112f, 38f);

        _modeButton.Pressed += ToggleMode;

        footer.AddChild(_modeButton);

        _upgradeButton = new Button();
        _upgradeButton.CustomMinimumSize =
            new Vector2(150f, 38f);

        _upgradeButton.Pressed += ToggleUpgradeMode;

        footer.AddChild(_upgradeButton);

        UpdateModeControls();
    }

    private void ToggleMode()
    {
        _mode = _mode == PickerMode.Cards
            ? PickerMode.Relics
            : PickerMode.Cards;

        _page = 0;

        UpdateModeControls();
        RefreshItems();

        OverlayBootstrap.Trace(
            "Picker mode changed: " + _mode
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

        if (_modeButton != null)
        {
            _modeButton.Text = cardMode
                ? "切到遗物"
                : "切到卡牌";
        }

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
            _searchBox.PlaceholderText = cardMode
                ? "搜索卡牌名称或内部 ID"
                : "搜索遗物名称或内部 ID";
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
            _cardGrid == null ||
            !GodotObject.IsInstanceValid(_cardGrid)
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

            if (_mode == PickerMode.Cards)
            {
                RefreshCards(search);
            }
            else
            {
                RefreshRelics(search);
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
    }

    private void RefreshCards(string search)
    {
        List<CardModel> cards = ModelDb.AllCards
            .Where(card =>
            {
                string title =
                    card.Title ?? card.Id.Entry;

                string id = card.Id.Entry;

                return string.IsNullOrEmpty(search) ||
                       title.ToLowerInvariant().Contains(search) ||
                       id.ToLowerInvariant().Contains(search);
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

        int start = _page * CardsPerPage;
        int end = Math.Min(start + CardsPerPage, cards.Count);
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

                string id = relic.Id.Entry;

                return string.IsNullOrEmpty(search) ||
                       title.ToLowerInvariant().Contains(search) ||
                       id.ToLowerInvariant().Contains(search);
            })
            .OrderBy(
                RelicPickerCatalog.GetTitle,
                StringComparer.OrdinalIgnoreCase
            )
            .ToList();

        if (relics.Count == 0)
        {
            _previousButton.Disabled = true;
            _nextButton.Disabled = true;

            _pageLabel.Text = "共 0 件遗物";

            ShowGridMessage(
                "没有找到遗物。请确认游戏已进入正式运行。"
            );

            return;
        }

        PreparePagination(relics.Count, "件");

        int start = _page * CardsPerPage;
        int end = Math.Min(start + CardsPerPage, relics.Count);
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

    private bool PreparePagination(
        int itemCount,
        string unit
    )
    {
        int totalPages = Math.Max(
            1,
            (itemCount + CardsPerPage - 1) /
            CardsPerPage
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
            rows * CardHeight +
            (rows - 1) * CardGapY;

        _cardGrid.CustomMinimumSize =
            new Vector2(GridWidth, gridHeight);

        _cardGrid.Size =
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
            itemsInThisRow * CardWidth +
            (itemsInThisRow - 1) * CardGapX;

        float rowStartX =
            (GridWidth - rowWidth) * 0.5f;

        return new Vector2(
            rowStartX + column * (CardWidth + CardGapX),
            GridPaddingY + row * (CardHeight + CardGapY)
        );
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

        Panel cardCell = new();
        cardCell.Position = GetCellPosition(
            indexInPage,
            shownCount
        );

        cardCell.Size =
            new Vector2(CardWidth, CardHeight);

        cardCell.MouseFilter =
            Control.MouseFilterEnum.Pass;

        cardCell.AddThemeStyleboxOverride(
            "panel",
            CreateItemStyle(showUpgrade)
        );

        _cardGrid.AddChild(cardCell);

        AddCardTitle(
            cardCell,
            cardModel,
            showUpgrade
        );

        AddCardPortrait(cardCell, cardModel);

        AddCardInfo(
            cardCell,
            cardModel,
            showUpgrade
        );

        AddClickLayer(
            cardCell,
            () => SelectCard(cardModel)
        );

        if (showUpgrade)
        {
            AddUpgradeBadge(cardCell);
        }

        if (
            CardPickerState.SelectedCardId ==
            cardModel.Id.Entry
        )
        {
            AddSelectedBorder(
                cardCell,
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
        Panel relicCell = new();

        relicCell.Position = GetCellPosition(
            indexInPage,
            shownCount
        );

        relicCell.Size =
            new Vector2(CardWidth, CardHeight);

        relicCell.MouseFilter =
            Control.MouseFilterEnum.Pass;

        relicCell.AddThemeStyleboxOverride(
            "panel",
            CreateItemStyle(false)
        );

        _cardGrid.AddChild(relicCell);

        AddRelicTitle(relicCell, relicModel);
        AddRelicIcon(relicCell, relicModel);
        AddRelicInfo(relicCell, relicModel);

        AddClickLayer(
            relicCell,
            () => SelectRelic(relicModel)
        );

        if (
            CardPickerState.SelectedRelicId ==
            relicModel.Id.Entry
        )
        {
            AddSelectedBorder(relicCell, false);
        }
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

    private void AddCardTitle(
        Panel cardCell,
        CardModel cardModel,
        bool showUpgrade
    )
    {
        Label title = new();

        string cardTitle =
            cardModel.Title ?? cardModel.Id.Entry;

        title.Text = showUpgrade
            ? cardTitle + " +"
            : cardTitle;

        title.Position = new Vector2(8f, 6f);
        title.Size = new Vector2(
            CardWidth - 16f,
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
            showUpgrade
                ? new Color(0.45f, 1f, 0.55f, 1f)
                : new Color(1f, 0.87f, 0.4f, 1f)
        );

        cardCell.AddChild(title);
    }

    private void AddCardPortrait(
        Panel cardCell,
        CardModel cardModel
    )
    {
        TextureRect portrait = new();

        portrait.Position = new Vector2(8f, 38f);
        portrait.Size = new Vector2(
            CardWidth - 16f,
            132f
        );

        portrait.Texture = cardModel.Portrait;

        portrait.ExpandMode =
            TextureRect.ExpandModeEnum.IgnoreSize;

        portrait.StretchMode =
            TextureRect.StretchModeEnum.KeepAspectCentered;

        portrait.MouseFilter =
            Control.MouseFilterEnum.Ignore;

        cardCell.AddChild(portrait);
    }

    private void AddCardInfo(
        Panel cardCell,
        CardModel cardModel,
        bool showUpgrade
    )
    {
        Label info = new();

        string modeText = showUpgrade
            ? "升级版奖励"
            : "普通版奖励";

        info.Text =
            $"{cardModel.Type} · {cardModel.Rarity} · {modeText}\n" +
            cardModel.Id.Entry;

        info.Position = new Vector2(10f, 174f);
        info.Size = new Vector2(
            CardWidth - 20f,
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
            showUpgrade
                ? new Color(0.55f, 1f, 0.65f, 1f)
                : new Color(0.75f, 0.83f, 0.95f, 1f)
        );

        cardCell.AddChild(info);
    }

    private void AddRelicTitle(
        Panel relicCell,
        RelicModel relicModel
    )
    {
        Label title = new();

        title.Text =
            RelicPickerCatalog.GetTitle(relicModel);

        title.Position = new Vector2(8f, 6f);
        title.Size = new Vector2(
            CardWidth - 16f,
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
            new Color(1f, 0.87f, 0.4f, 1f)
        );

        relicCell.AddChild(title);
    }

    private void AddRelicIcon(
        Panel relicCell,
        RelicModel relicModel
    )
    {
        TextureRect icon = new();

        icon.Position = new Vector2(80f, 40f);
        icon.Size = new Vector2(120f, 120f);

        icon.Texture = relicModel.BigIcon;

        icon.ExpandMode =
            TextureRect.ExpandModeEnum.IgnoreSize;

        icon.StretchMode =
            TextureRect.StretchModeEnum.KeepAspectCentered;

        icon.MouseFilter =
            Control.MouseFilterEnum.Ignore;

        relicCell.AddChild(icon);
    }

    private void AddRelicInfo(
        Panel relicCell,
        RelicModel relicModel
    )
    {
        Label info = new();

        info.Text =
            $"遗物 · {relicModel.Rarity}\n" +
            relicModel.Id.Entry;

        info.Position = new Vector2(10f, 174f);
        info.Size = new Vector2(
            CardWidth - 20f,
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

        relicCell.AddChild(info);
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

    private void AddUpgradeBadge(Panel cardCell)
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

        cardCell.AddChild(badge);
    }

    private void AddSelectedBorder(
        Panel cell,
        bool selectedUpgraded
    )
    {
        Panel border = new();

        border.Position = new Vector2(-3f, -3f);

        border.Size = new Vector2(
            CardWidth + 6f,
            CardHeight + 6f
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

    private void ClearCurrentSelection()
    {
        if (_mode == PickerMode.Cards)
        {
            CardPickerState.ClearCard();

            OverlayBootstrap.Trace(
                "Selected card cleared"
            );
        }
        else
        {
            CardPickerState.ClearRelic();

            OverlayBootstrap.Trace(
                "Selected relic cleared"
            );
        }

        RefreshItems();
    }

    private void ShowGridMessage(string text)
    {
        _cardGrid.CustomMinimumSize =
            new Vector2(GridWidth, 480f);

        _cardGrid.Size =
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

        _cardGrid.AddChild(message);
    }

    private void UpdateSelectedLabel()
    {
        if (_mode == PickerMode.Cards)
        {
            UpdateCardSelectedLabel();
            return;
        }

        UpdateRelicSelectedLabel();
    }

    private void UpdateCardSelectedLabel()
    {
        if (string.IsNullOrEmpty(CardPickerState.SelectedCardId))
        {
            string modeText = _showUpgradedCards
                ? "升级卡牌模式"
                : "普通卡牌模式";

            _selectedLabel.Text =
                "当前未标记卡牌：下一次战斗卡牌奖励不会被替换。 · " +
                modeText;

            return;
        }

        string rewardType =
            CardPickerState.SelectedCardUpgraded
                ? "升级版奖励"
                : "普通版奖励";

        _selectedLabel.Text =
            "当前标记卡牌： " +
            CardPickerState.SelectedCardTitle +
            " [" +
            CardPickerState.SelectedCardId +
            "] · " +
            rewardType;
    }

    private void UpdateRelicSelectedLabel()
    {
        if (string.IsNullOrEmpty(CardPickerState.SelectedRelicId))
        {
            _selectedLabel.Text =
                "当前未标记遗物：精英奖励、商店遗物都不会被替换。宝箱永远不受影响。";

            return;
        }

        _selectedLabel.Text =
            "当前标记遗物： " +
            CardPickerState.SelectedRelicTitle +
            " [" +
            CardPickerState.SelectedRelicId +
            "] · 下一次精英遗物奖励或商店第一个遗物将替换为它。";
    }

    private void ClearGrid()
    {
        foreach (Node child in _cardGrid.GetChildren())
        {
            _cardGrid.RemoveChild(child);
            child.QueueFree();
        }
    }
}
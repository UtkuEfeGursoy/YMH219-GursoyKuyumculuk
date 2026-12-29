using DevExpress.LookAndFeel;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Views.Grid;

namespace KuyumcuAI.Desktop.Theme;

/// <summary>
/// 100% Unified Obsidian Black &amp; Luxury Gold (Siyah &amp; Altın Sarısı) Theme.
/// Zero white patches, crisp high-contrast gold &amp; ivory typography on obsidian cards.
/// </summary>
public static class AtelierTheme
{
    public static readonly Color Canvas = Color.FromArgb(10, 9, 7);               // Pure Obsidian #0A0907
    public static readonly Color SurfaceWhite = Color.FromArgb(20, 18, 15);       // Matte Onyx Card #14120F
    public static readonly Color SurfaceSoft = Color.FromArgb(30, 26, 20);        // Elevated Charcoal #1E1A14
    public static readonly Color SidebarBg = Color.FromArgb(13, 11, 9);           // Void Black #0D0B09
    public static readonly Color SidebarHover = Color.FromArgb(36, 30, 18);       // Dark Gold Hover
    public static readonly Color SidebarActive = Color.FromArgb(46, 36, 14);      // Deep Gold-Black Active

    public static readonly Color BorderSubtle = Color.FromArgb(62, 50, 28);       // Antique Bronze-Gold Border
    public static readonly Color BorderGold = Color.FromArgb(212, 175, 55);         // Antique Gold #D4AF37

    public static readonly Color Gold = Color.FromArgb(212, 175, 55);               // Primary Antique Gold #D4AF37
    public static readonly Color GoldHover = Color.FromArgb(229, 193, 88);          // Luminous Antique Gold #E5C158
    public static readonly Color GoldPressed = Color.FromArgb(176, 141, 38);        // Deep Burnished Antique Gold #B08D26
    public static readonly Color GoldDark = Color.FromArgb(224, 190, 96);           // Readable Antique Gold Text on Black
    public static readonly Color GoldSoftBg = Color.FromArgb(36, 28, 13);           // Warm Gold-Black Tinted Panel

    public static readonly Color InkPrimary = Color.FromArgb(248, 244, 236);        // Crisp Pearl Ivory #F8F4EC
    public static readonly Color TextPrimary = InkPrimary;                          // Alias for consistent foreground usage
    public static readonly Color InkSecondary = Color.FromArgb(184, 172, 153);      // Warm Champagne Gray
    public static readonly Color InkLight = Color.FromArgb(245, 240, 230);          // Sidebar Ivory Text

    public static readonly Color Success = Color.FromArgb(52, 211, 153);          // Emerald Green #34D399
    public static readonly Color SuccessBg = Color.FromArgb(16, 48, 36);
    public static readonly Color Warning = Color.FromArgb(251, 191, 36);          // Amber #FBBF24
    public static readonly Color WarningBg = Color.FromArgb(52, 38, 12);
    public static readonly Color Danger = Color.FromArgb(248, 113, 113);          // Coral Red #F87171
    public static readonly Color DangerBg = Color.FromArgb(58, 20, 20);

    public static readonly Font DisplaySerif = new("Georgia", 13.5f, FontStyle.Bold);
    public static readonly Font DisplaySerifLarge = new("Georgia", 20.5f, FontStyle.Bold);
    public static readonly Font FontGridRegular = new("Segoe UI", 10.2f, FontStyle.Regular);
    public static readonly Font FontGridBold = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font FontHeaderBold = new("Segoe UI", 9.8f, FontStyle.Bold);
    public static readonly Font FontNavRegular = new("Segoe UI", 9.8f, FontStyle.Regular);
    public static readonly Font FontNavBold = new("Segoe UI", 9.8f, FontStyle.Bold);
    public static readonly Font FontBrandSub = new("Segoe UI", 8.5f, FontStyle.Bold);
    public static readonly Font FontSmallBold = new("Segoe UI", 8.2f, FontStyle.Bold);
    public static readonly Font FontButtonCompact = new("Segoe UI", 8.8f, FontStyle.Bold);
    public static readonly Font FontTickerPrice = new("Segoe UI", 12.0f, FontStyle.Bold);

    private static readonly Font FontButtonGold = new("Segoe UI", 10f, FontStyle.Bold);
    private static readonly Font FontKpiTitle = new("Segoe UI", 9f, FontStyle.Bold);
    private static readonly Font FontKpiValue = new("Segoe UI", 19f, FontStyle.Bold);
    private static readonly Font FontKpiSub = new("Segoe UI", 8.8f, FontStyle.Regular);
    private static readonly Font FontDialogTitle = new("Segoe UI", 12.5f, FontStyle.Bold);
    private static readonly Font FontDialogSub = new("Segoe UI", 9f, FontStyle.Regular);
    private static readonly Font FontSectionTitle = new("Segoe UI", 10.5f, FontStyle.Bold);
    private static readonly Font FontPageTitle = new("Segoe UI", 16f, FontStyle.Bold);
    private static readonly Font FontPageSub = new("Segoe UI", 9.5f, FontStyle.Regular);

    public static void SafeInvokeAsync(Control control, Func<Task> action)
    {
        if (!control.IsHandleCreated || control.IsDisposed) return;
        control.BeginInvoke(async () =>
        {
            try
            {
                if (!control.IsDisposed)
                    await action();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AtelierTheme.SafeInvokeAsync] {ex}");
            }
        });
    }

    public static void StyleCard(PanelControl panel, Color? backColor = null, Color? borderColor = null)
    {
        var bg = backColor ?? SurfaceWhite;
        var border = borderColor ?? BorderSubtle;

        panel.LookAndFeel.UseDefaultLookAndFeel = false;
        panel.LookAndFeel.Style = LookAndFeelStyle.Flat;
        panel.BackColor = bg;
        panel.Appearance.BackColor = bg;
        panel.Appearance.Options.UseBackColor = true;
        panel.BorderStyle = BorderStyles.Simple;
        panel.Appearance.BorderColor = border;
        panel.Appearance.Options.UseBorderColor = true;
    }

    public static void StyleGoldButton(SimpleButton btn)
    {
        btn.LookAndFeel.UseDefaultLookAndFeel = false;
        btn.LookAndFeel.Style = LookAndFeelStyle.Flat;
        btn.Appearance.BackColor = Gold;
        btn.Appearance.ForeColor = Color.FromArgb(12, 10, 6);
        btn.Appearance.BorderColor = GoldHover;
        btn.Appearance.Font = FontButtonGold;
        btn.Appearance.Options.UseBackColor = true;
        btn.Appearance.Options.UseForeColor = true;
        btn.Appearance.Options.UseBorderColor = true;
        btn.Appearance.Options.UseFont = true;

        btn.AppearanceHovered.BackColor = GoldHover;
        btn.AppearanceHovered.ForeColor = Color.FromArgb(12, 10, 6);
        btn.AppearanceHovered.BorderColor = Color.FromArgb(254, 240, 138);
        btn.AppearanceHovered.Options.UseBackColor = true;
        btn.AppearanceHovered.Options.UseForeColor = true;
        btn.AppearanceHovered.Options.UseBorderColor = true;

        btn.AppearancePressed.BackColor = GoldPressed;
        btn.AppearancePressed.ForeColor = Color.FromArgb(12, 10, 6);
        btn.AppearancePressed.BorderColor = Gold;
        btn.AppearancePressed.Options.UseBackColor = true;
        btn.AppearancePressed.Options.UseForeColor = true;
        btn.AppearancePressed.Options.UseBorderColor = true;

        btn.AppearanceDisabled.BackColor = SurfaceSoft;
        btn.AppearanceDisabled.ForeColor = InkSecondary;
        btn.AppearanceDisabled.BorderColor = BorderSubtle;
        btn.AppearanceDisabled.Options.UseBackColor = true;
        btn.AppearanceDisabled.Options.UseForeColor = true;
        btn.AppearanceDisabled.Options.UseBorderColor = true;

        btn.Cursor = Cursors.Hand;
    }

    public static void StyleGhostButton(SimpleButton btn)
    {
        btn.LookAndFeel.UseDefaultLookAndFeel = false;
        btn.LookAndFeel.Style = LookAndFeelStyle.Flat;
        btn.Appearance.BackColor = SurfaceSoft;
        btn.Appearance.ForeColor = GoldHover;
        btn.Appearance.BorderColor = Color.FromArgb(95, 76, 32);
        btn.Appearance.Font = FontGridBold;
        btn.Appearance.Options.UseBackColor = true;
        btn.Appearance.Options.UseForeColor = true;
        btn.Appearance.Options.UseBorderColor = true;
        btn.Appearance.Options.UseFont = true;

        btn.AppearanceHovered.BackColor = SidebarActive;
        btn.AppearanceHovered.ForeColor = Color.FromArgb(254, 240, 138);
        btn.AppearanceHovered.BorderColor = Gold;
        btn.AppearanceHovered.Options.UseBackColor = true;
        btn.AppearanceHovered.Options.UseForeColor = true;
        btn.AppearanceHovered.Options.UseBorderColor = true;

        btn.AppearancePressed.BackColor = Color.FromArgb(58, 44, 16);
        btn.AppearancePressed.ForeColor = GoldHover;
        btn.AppearancePressed.BorderColor = GoldHover;
        btn.AppearancePressed.Options.UseBackColor = true;
        btn.AppearancePressed.Options.UseForeColor = true;
        btn.AppearancePressed.Options.UseBorderColor = true;

        btn.AppearanceDisabled.BackColor = Canvas;
        btn.AppearanceDisabled.ForeColor = Color.FromArgb(120, 110, 95);
        btn.AppearanceDisabled.BorderColor = BorderSubtle;
        btn.AppearanceDisabled.Options.UseBackColor = true;
        btn.AppearanceDisabled.Options.UseForeColor = true;
        btn.AppearanceDisabled.Options.UseBorderColor = true;

        btn.Cursor = Cursors.Hand;
    }

    public static void StyleDangerButton(SimpleButton btn)
    {
        btn.LookAndFeel.UseDefaultLookAndFeel = false;
        btn.LookAndFeel.Style = LookAndFeelStyle.Flat;
        btn.Appearance.BackColor = DangerBg;
        btn.Appearance.ForeColor = Danger;
        btn.Appearance.BorderColor = Color.FromArgb(132, 46, 46);
        btn.Appearance.Font = FontGridBold;
        btn.Appearance.Options.UseBackColor = true;
        btn.Appearance.Options.UseForeColor = true;
        btn.Appearance.Options.UseBorderColor = true;
        btn.Appearance.Options.UseFont = true;

        btn.AppearanceHovered.BackColor = Color.FromArgb(82, 26, 26);
        btn.AppearanceHovered.ForeColor = Color.FromArgb(254, 202, 202);
        btn.AppearanceHovered.BorderColor = Danger;
        btn.AppearanceHovered.Options.UseBackColor = true;
        btn.AppearanceHovered.Options.UseForeColor = true;
        btn.AppearanceHovered.Options.UseBorderColor = true;

        btn.AppearancePressed.BackColor = Color.FromArgb(98, 30, 30);
        btn.AppearancePressed.ForeColor = TextPrimary;
        btn.AppearancePressed.BorderColor = Danger;
        btn.AppearancePressed.Options.UseBackColor = true;
        btn.AppearancePressed.Options.UseForeColor = true;
        btn.AppearancePressed.Options.UseBorderColor = true;

        btn.Cursor = Cursors.Hand;
    }

    public static void StyleTextEdit(TextEdit edit)
    {
        edit.LookAndFeel.UseDefaultLookAndFeel = false;
        edit.LookAndFeel.Style = LookAndFeelStyle.Flat;
        edit.Properties.BorderStyle = BorderStyles.Simple;

        edit.Properties.Appearance.BackColor = SurfaceSoft;
        edit.Properties.Appearance.ForeColor = InkPrimary;
        edit.Properties.Appearance.BorderColor = BorderSubtle;
        edit.Properties.Appearance.Options.UseBackColor = true;
        edit.Properties.Appearance.Options.UseForeColor = true;
        edit.Properties.Appearance.Options.UseBorderColor = true;

        edit.Properties.AppearanceFocused.BackColor = Color.FromArgb(36, 30, 20);
        edit.Properties.AppearanceFocused.ForeColor = InkPrimary;
        edit.Properties.AppearanceFocused.BorderColor = Gold;
        edit.Properties.AppearanceFocused.Options.UseBackColor = true;
        edit.Properties.AppearanceFocused.Options.UseForeColor = true;
        edit.Properties.AppearanceFocused.Options.UseBorderColor = true;

        edit.Properties.AppearanceDisabled.BackColor = Canvas;
        edit.Properties.AppearanceDisabled.ForeColor = InkSecondary;
        edit.Properties.AppearanceDisabled.BorderColor = Color.FromArgb(42, 35, 22);
        edit.Properties.AppearanceDisabled.Options.UseBackColor = true;
        edit.Properties.AppearanceDisabled.Options.UseForeColor = true;
        edit.Properties.AppearanceDisabled.Options.UseBorderColor = true;

        edit.Properties.AppearanceReadOnly.BackColor = SurfaceWhite;
        edit.Properties.AppearanceReadOnly.ForeColor = InkSecondary;
        edit.Properties.AppearanceReadOnly.Options.UseBackColor = true;
        edit.Properties.AppearanceReadOnly.Options.UseForeColor = true;

        if (edit is PopupBaseEdit popup)
        {
            popup.Properties.PopupBorderStyle = PopupBorderStyles.Simple;
            popup.Properties.AppearanceDropDown.BackColor = SurfaceWhite;
            popup.Properties.AppearanceDropDown.ForeColor = InkPrimary;
            popup.Properties.AppearanceDropDown.Options.UseBackColor = true;
            popup.Properties.AppearanceDropDown.Options.UseForeColor = true;
        }

        if (edit is ButtonEdit btnEdit)
        {
            foreach (EditorButton btn in btnEdit.Properties.Buttons)
            {
                btn.Appearance.BackColor = Color.FromArgb(38, 32, 22);
                btn.Appearance.ForeColor = GoldHover;
                btn.Appearance.Options.UseBackColor = true;
                btn.Appearance.Options.UseForeColor = true;
            }
        }
    }

    public static void StyleSpinEdit(SpinEdit edit) => StyleTextEdit(edit);

    public static void StyleComboBox(ComboBoxEdit edit)
    {
        StyleTextEdit(edit);
        edit.Properties.AllowMouseWheel = false;
    }

    public static void StyleCheckEdit(CheckEdit check)
    {
        check.LookAndFeel.UseDefaultLookAndFeel = false;
        check.LookAndFeel.Style = LookAndFeelStyle.Flat;
        check.BackColor = Color.Transparent;
        check.Properties.Appearance.BackColor = Color.Transparent;
        check.Properties.Appearance.ForeColor = InkPrimary;
        check.Properties.Appearance.Options.UseBackColor = true;
        check.Properties.Appearance.Options.UseForeColor = true;
        check.Cursor = Cursors.Hand;
    }

    public static void StyleSplitContainer(SplitContainerControl split)
    {
        split.LookAndFeel.UseDefaultLookAndFeel = false;
        split.LookAndFeel.Style = LookAndFeelStyle.Flat;
        split.BorderStyle = BorderStyles.NoBorder;
        split.BackColor = Canvas;
        split.Appearance.BackColor = Canvas;
        split.Appearance.Options.UseBackColor = true;
        split.Panel1.Appearance.BackColor = Canvas;
        split.Panel1.Appearance.Options.UseBackColor = true;
        split.Panel2.Appearance.BackColor = Canvas;
        split.Panel2.Appearance.Options.UseBackColor = true;
    }

    public static void StyleDialog(XtraForm dialog)
    {
        dialog.BackColor = Canvas;
        dialog.Appearance.BackColor = Canvas;
        dialog.Appearance.ForeColor = InkPrimary;
        dialog.Appearance.Options.UseBackColor = true;
        dialog.Appearance.Options.UseForeColor = true;
    }

    public static void StyleGridView(GridView view, bool editable = false)
    {
        view.OptionsBehavior.Editable = editable;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsView.ShowVerticalLines = DefaultBoolean.False;
        view.OptionsView.ShowHorizontalLines = DefaultBoolean.True;
        view.OptionsView.EnableAppearanceEvenRow = true;
        view.OptionsView.RowAutoHeight = true;
        view.BorderStyle = BorderStyles.NoBorder;
        view.RowHeight = 42;
        view.ColumnPanelRowHeight = 42;

        view.Appearance.Row.BackColor = Color.FromArgb(18, 16, 13);
        view.Appearance.Row.ForeColor = InkPrimary;
        view.Appearance.Row.Font = FontGridRegular;
        view.Appearance.Row.TextOptions.VAlignment = VertAlignment.Center;
        view.Appearance.Row.Options.UseBackColor = true;
        view.Appearance.Row.Options.UseForeColor = true;
        view.Appearance.Row.Options.UseFont = true;
        view.Appearance.Row.Options.UseTextOptions = true;

        view.Appearance.EvenRow.BackColor = Color.FromArgb(26, 23, 18);
        view.Appearance.EvenRow.ForeColor = InkPrimary;
        view.Appearance.EvenRow.Options.UseBackColor = true;
        view.Appearance.EvenRow.Options.UseForeColor = true;

        view.Appearance.HeaderPanel.BackColor = Color.FromArgb(28, 23, 15);
        view.Appearance.HeaderPanel.ForeColor = GoldHover;
        view.Appearance.HeaderPanel.Font = FontHeaderBold;
        view.Appearance.HeaderPanel.Options.UseBackColor = true;
        view.Appearance.HeaderPanel.Options.UseForeColor = true;
        view.Appearance.HeaderPanel.Options.UseFont = true;

        view.Appearance.FocusedRow.BackColor = Color.FromArgb(62, 48, 16);
        view.Appearance.FocusedRow.ForeColor = Color.FromArgb(255, 250, 236);
        view.Appearance.FocusedRow.Options.UseBackColor = true;
        view.Appearance.FocusedRow.Options.UseForeColor = true;

        view.Appearance.SelectedRow.BackColor = Color.FromArgb(62, 48, 16);
        view.Appearance.SelectedRow.ForeColor = Color.FromArgb(255, 250, 236);
        view.Appearance.SelectedRow.Options.UseBackColor = true;
        view.Appearance.SelectedRow.Options.UseForeColor = true;

        view.Appearance.HideSelectionRow.BackColor = Color.FromArgb(46, 36, 16);
        view.Appearance.HideSelectionRow.ForeColor = InkPrimary;
        view.Appearance.HideSelectionRow.Options.UseBackColor = true;
        view.Appearance.HideSelectionRow.Options.UseForeColor = true;

        view.OptionsSelection.EnableAppearanceFocusedCell = false;

        view.Appearance.HorzLine.BackColor = Color.FromArgb(42, 35, 22);
        view.Appearance.HorzLine.Options.UseBackColor = true;
        view.Appearance.VertLine.BackColor = Color.FromArgb(28, 23, 15);
        view.Appearance.VertLine.Options.UseBackColor = true;

        view.Appearance.FilterPanel.BackColor = SurfaceSoft;
        view.Appearance.FilterPanel.ForeColor = InkPrimary;
        view.Appearance.FilterPanel.Options.UseBackColor = true;
        view.Appearance.FilterPanel.Options.UseForeColor = true;

        view.Appearance.Empty.BackColor = Color.FromArgb(18, 16, 13);
        view.Appearance.Empty.Options.UseBackColor = true;

        view.Appearance.FooterPanel.BackColor = Color.FromArgb(26, 22, 16);
        view.Appearance.FooterPanel.ForeColor = GoldHover;
        view.Appearance.FooterPanel.Options.UseBackColor = true;
        view.Appearance.FooterPanel.Options.UseForeColor = true;

        view.CustomDrawColumnHeader -= OnCustomDrawColumnHeader;
        view.CustomDrawColumnHeader += OnCustomDrawColumnHeader;
        view.CustomDrawEmptyForeground -= OnCustomDrawEmptyForeground;
        view.CustomDrawEmptyForeground += OnCustomDrawEmptyForeground;

        if (view.GridControl is not null)
        {
            view.GridControl.LookAndFeel.UseDefaultLookAndFeel = false;
            view.GridControl.LookAndFeel.Style = LookAndFeelStyle.Flat;
            view.GridControl.BackColor = Color.FromArgb(18, 16, 13);
            view.GridControl.Cursor = Cursors.Hand;
        }
    }

    private static void OnCustomDrawColumnHeader(object? sender, ColumnHeaderCustomDrawEventArgs e)
    {
        var rect = e.Bounds;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        using var bg = new SolidBrush(Color.FromArgb(28, 23, 15));
        e.Graphics.FillRectangle(bg, rect);

        using var borderPen = new Pen(Color.FromArgb(95, 76, 32), 1.5f);
        e.Graphics.DrawLine(borderPen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);

        if (e.Column is not null)
        {
            var caption = e.Column.Caption;
            var textRect = new RectangleF(rect.X + 10f, rect.Y + 2f, Math.Max(4f, rect.Width - 20f), Math.Max(4f, rect.Height - 5f));
            var hAlign = e.Column.AppearanceHeader.HAlignment;
            if (hAlign == HorzAlignment.Default && e.Column.DisplayFormat.FormatType == FormatType.Numeric)
                hAlign = HorzAlignment.Far;

            using var fmt = new StringFormat
            {
                Alignment = hAlign == HorzAlignment.Far ? StringAlignment.Far : hAlign == HorzAlignment.Center ? StringAlignment.Center : StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            using var brush = new SolidBrush(GoldHover);
            e.Graphics.DrawString(caption, FontHeaderBold, brush, textRect, fmt);
        }

        e.Handled = true;
    }

    private static void OnCustomDrawEmptyForeground(object? sender, DevExpress.XtraGrid.Views.Base.CustomDrawEventArgs e)
    {
        if (sender is not GridView view || view.RowCount > 0) return;
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var brush = new SolidBrush(InkSecondary);
        e.Graphics.DrawString("Kayıt bulunmuyor", FontGridRegular, brush, e.Bounds, fmt);
    }

    public static PanelControl CreateKpiCard(string title, out LabelControl valueLabel, out LabelControl subLabel, Color? accentColor = null)
    {
        var card = new PanelControl { Height = 108, Padding = new Padding(16, 12, 16, 12) };
        StyleCard(card, SurfaceWhite, BorderSubtle);

        var lblTitle = new LabelControl
        {
            Text = title.ToUpper(new System.Globalization.CultureInfo("tr-TR")),
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 20,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        lblTitle.Appearance.ForeColor = InkSecondary;
        lblTitle.Appearance.Font = FontKpiTitle;
        lblTitle.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        lblTitle.Appearance.Options.UseForeColor = true;
        lblTitle.Appearance.Options.UseFont = true;

        valueLabel = new LabelControl
        {
            Text = "0,00",
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 40,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        valueLabel.Appearance.ForeColor = accentColor ?? GoldHover;
        valueLabel.Appearance.Font = FontKpiValue;
        valueLabel.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        valueLabel.Appearance.Options.UseForeColor = true;
        valueLabel.Appearance.Options.UseFont = true;

        subLabel = new LabelControl
        {
            Text = "",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        subLabel.Appearance.ForeColor = InkSecondary;
        subLabel.Appearance.Font = FontKpiSub;
        subLabel.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        subLabel.Appearance.Options.UseForeColor = true;
        subLabel.Appearance.Options.UseFont = true;

        card.Controls.Add(subLabel);
        card.Controls.Add(valueLabel);
        card.Controls.Add(lblTitle);
        return card;
    }

    public static LabelControl CreateSectionTitle(string text)
    {
        var lbl = new LabelControl
        {
            Text = text,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 28,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        lbl.Appearance.ForeColor = GoldHover;
        lbl.Appearance.Font = FontSectionTitle;
        lbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        lbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        lbl.Appearance.Options.UseForeColor = true;
        lbl.Appearance.Options.UseFont = true;
        return lbl;
    }

    public static LabelControl CreatePageHeader(string titleText, string subtitleText, out PanelControl wrapper)
    {
        wrapper = new PanelControl { Dock = DockStyle.Top, Height = 58, BorderStyle = BorderStyles.NoBorder };
        wrapper.LookAndFeel.UseDefaultLookAndFeel = false;
        wrapper.LookAndFeel.Style = LookAndFeelStyle.Flat;
        wrapper.BackColor = Canvas;
        wrapper.Appearance.BackColor = Canvas;
        wrapper.Appearance.Options.UseBackColor = true;

        var title = new LabelControl
        {
            Text = titleText,
            Dock = DockStyle.Top,
            Height = 32,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        title.Appearance.ForeColor = InkPrimary;
        title.Appearance.Font = FontPageTitle;
        title.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        title.Appearance.Options.UseForeColor = true;
        title.Appearance.Options.UseFont = true;

        var sub = new LabelControl
        {
            Text = subtitleText,
            Dock = DockStyle.Bottom,
            Height = 22,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        sub.Appearance.ForeColor = InkSecondary;
        sub.Appearance.Font = FontPageSub;
        sub.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        sub.Appearance.Options.UseForeColor = true;
        sub.Appearance.Options.UseFont = true;

        wrapper.Controls.Add(sub);
        wrapper.Controls.Add(title);
        return sub;
    }

    public static void ShowDetailDialog(
        IWin32Window owner,
        string title,
        string subtitle,
        IEnumerable<(string Label, string Value)> details,
        string? primaryActionText = null,
        Action? onPrimaryAction = null)
    {
        using var dlg = new XtraForm
        {
            Text = title,
            Size = new Size(540, 470),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        StyleDialog(dlg);
        dlg.BackColor = SurfaceWhite;
        dlg.Appearance.BackColor = SurfaceWhite;

        var header = new PanelControl { Dock = DockStyle.Top, Height = 68, Padding = new Padding(18, 12, 18, 8), BorderStyle = BorderStyles.NoBorder };
        header.LookAndFeel.UseDefaultLookAndFeel = false;
        header.LookAndFeel.Style = LookAndFeelStyle.Flat;
        header.BackColor = Color.FromArgb(28, 23, 15);
        header.Appearance.BackColor = Color.FromArgb(28, 23, 15);
        header.Appearance.Options.UseBackColor = true;

        var titleLbl = new LabelControl
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 26,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        titleLbl.Appearance.ForeColor = GoldHover;
        titleLbl.Appearance.Font = FontDialogTitle;
        titleLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        titleLbl.Appearance.Options.UseForeColor = true;
        titleLbl.Appearance.Options.UseFont = true;

        var subLbl = new LabelControl
        {
            Text = subtitle,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        subLbl.Appearance.ForeColor = InkSecondary;
        subLbl.Appearance.Font = FontDialogSub;
        subLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        subLbl.Appearance.Options.UseForeColor = true;
        subLbl.Appearance.Options.UseFont = true;

        header.Controls.Add(subLbl);
        header.Controls.Add(titleLbl);

        var scroll = new XtraScrollableControl
        {
            Dock = DockStyle.Fill,
            BackColor = SurfaceWhite,
            Padding = new Padding(16, 12, 16, 12)
        };
        scroll.LookAndFeel.UseDefaultLookAndFeel = false;
        scroll.LookAndFeel.Style = LookAndFeelStyle.Flat;
        scroll.Appearance.BackColor = SurfaceWhite;
        scroll.Appearance.Options.UseBackColor = true;

        var list = details.ToList();
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = list.Count,
            BackColor = SurfaceWhite,
            Padding = new Padding(0)
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        int valueColumnWidth = Math.Max(180, dlg.ClientSize.Width - 32 - 24 - 155 - 24);
        for (int i = 0; i < list.Count; i++)
        {
            var (label, value) = list[i];
            var displayVal = string.IsNullOrWhiteSpace(value) ? "—" : value;
            var measured = TextRenderer.MeasureText(
                displayVal,
                FontGridRegular,
                new Size(valueColumnWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            int rowHeight = Math.Max(48, measured.Height + 20);
            var rowBg = i % 2 == 0 ? Color.FromArgb(24, 21, 17) : Color.FromArgb(32, 27, 20);
            var rowCard = new PanelControl
            {
                Dock = DockStyle.Fill,
                MinimumSize = new Size(0, rowHeight),
                Height = rowHeight,
                Margin = new Padding(0, 0, 0, 6),
                Padding = new Padding(12, 8, 12, 8)
            };
            StyleCard(rowCard, rowBg, Color.FromArgb(50, 40, 24));

            var lbl = new LabelControl
            {
                Text = label,
                Dock = DockStyle.Left,
                Width = 155,
                AutoSizeMode = LabelAutoSizeMode.None,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };
            lbl.Appearance.ForeColor = GoldDark;
            lbl.Appearance.Font = FontGridBold;
            lbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            lbl.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            lbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
            lbl.Appearance.Options.UseForeColor = true;
            lbl.Appearance.Options.UseFont = true;

            var val = new LabelControl
            {
                Text = displayVal,
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };
            val.Appearance.ForeColor = InkPrimary;
            val.Appearance.Font = FontGridRegular;
            val.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            val.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
            val.Appearance.Options.UseForeColor = true;
            val.Appearance.Options.UseFont = true;

            rowCard.Controls.Add(val);
            rowCard.Controls.Add(lbl);
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(rowCard, 0, i);
        }
        scroll.Controls.Add(stack);

        var footer = new PanelControl { Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(16, 8, 16, 12), BorderStyle = BorderStyles.NoBorder };
        footer.LookAndFeel.UseDefaultLookAndFeel = false;
        footer.LookAndFeel.Style = LookAndFeelStyle.Flat;
        footer.BackColor = Color.FromArgb(24, 20, 14);
        footer.Appearance.BackColor = Color.FromArgb(24, 20, 14);
        footer.Appearance.Options.UseBackColor = true;

        var closeBtn = new SimpleButton { Text = "Kapat", Dock = DockStyle.Right, Width = 104 };
        StyleGhostButton(closeBtn);
        closeBtn.Click += (_, _) => dlg.Close();
        footer.Controls.Add(closeBtn);

        if (!string.IsNullOrWhiteSpace(primaryActionText) && onPrimaryAction is not null)
        {
            var spacer = new PanelControl { Dock = DockStyle.Right, Width = 8, BorderStyle = BorderStyles.NoBorder };
            spacer.LookAndFeel.UseDefaultLookAndFeel = false;
            spacer.LookAndFeel.Style = LookAndFeelStyle.Flat;
            spacer.BackColor = Color.FromArgb(24, 20, 14);
            spacer.Appearance.BackColor = Color.FromArgb(24, 20, 14);
            spacer.Appearance.Options.UseBackColor = true;

            var actBtn = new SimpleButton { Text = primaryActionText, Dock = DockStyle.Right, Width = 185 };
            StyleGoldButton(actBtn);
            actBtn.Click += (_, _) =>
            {
                dlg.Close();
                onPrimaryAction();
            };
            footer.Controls.Add(spacer);
            footer.Controls.Add(actBtn);
        }

        dlg.Controls.Add(scroll);
        dlg.Controls.Add(footer);
        dlg.Controls.Add(header);
        dlg.ShowDialog(owner);
    }
}

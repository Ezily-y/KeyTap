using System.Drawing.Drawing2D;
using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using KeyInput;

partial class KeyTap
{
    readonly Dictionary<int, Rectangle> compact = new Dictionary<int, Rectangle>();
    Cap expand;
    bool full;
    Font smallKey;
    Control[] headerTools;
    HashSet<int> visibleKeys, draft;
    Banner picker;
    Label selectedCount;
    bool dragging, subtract;
    Point origin, end;
    Rectangle Marquee
    {
        get
        {
            return Rectangle.FromLTRB(Math.Min(origin.X, end.X), Math.Min(origin.Y, end.Y), Math.Max(origin.X, end.X) + 1, Math.Max(origin.Y, end.Y) + 1);
        }
    }

    Rectangle KeyRect(Slot slot, Size size)
    {
        float x = size.Width / 92f, y = size.Height / 271f;
        return new Rectangle((int)Math.Round(slot.X * x), (int)Math.Round((slot.Y * 44 + (slot.Y == 0 ? 0 : 7)) * y), (int)Math.Round(slot.W * x - 2 * y), (int)Math.Round((44 * slot.H - 3) * y));
    }

    bool Hit(Rectangle rect)
    {
        var box = Marquee;
        return box.Width <= 4 && box.Height <= 4 ? rect.Contains(origin) : rect.Contains(origin) || rect.Contains(end) || box.Contains(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
    }

    void PickKeys()
    {
        var box = Marquee;
        bool single = box.Width <= 4 && box.Height <= 4;
        foreach (var slot in layout)
        {
            if (!Hit(KeyRect(slot, picker.Size)))
                continue;
            if (subtract || (single && draft.Contains(slot.Key)))
                draft.Remove(slot.Key);
            else
                draft.Add(slot.Key);
        }

        dragging = false;
        picker.Capture = false;
        UpdateCount();
    }

    Bitmap pickerBase, pickerAdd, pickerRemove;
    bool redrawBase;
    readonly HashSet<int> previewKeys = new HashSet<int>();
    int shownCount = -1;

    void DrawPicker(object sender, PaintEventArgs e)
    {
        if (redrawBase)
        {
            using (var layer = Graphics.FromImage(pickerBase))
            {
                layer.DrawImageUnscaled(pickerRemove, 0, 0);
                foreach (var slot in layout)
                {
                    if (!draft.Contains(slot.Key)) continue;
                    var r = KeyRect(slot, picker.Size);
                    layer.DrawImage(pickerAdd, r, r, GraphicsUnit.Pixel);
                }
            }
            previewKeys.Clear();
            redrawBase = false;
        }
        if (dragging)
        {
            using (var layer = Graphics.FromImage(pickerBase))
            {
                foreach (var slot in layout)
                {
                    var r = KeyRect(slot, picker.Size);
                    bool inside = Hit(r);
                    if (inside == previewKeys.Contains(slot.Key)) continue;
                    if (inside) previewKeys.Add(slot.Key);
                    else previewKeys.Remove(slot.Key);
                    bool selected = inside ? !subtract : draft.Contains(slot.Key);
                    layer.DrawImage(selected ? pickerAdd : pickerRemove, r, r, GraphicsUnit.Pixel);
                }
            }
        }
        var g = e.Graphics;
        g.DrawImageUnscaled(pickerBase, 0, 0);
        if (!dragging) return;
        using (var tint = new SolidBrush(Color.FromArgb(45, violet)))
            g.FillRectangle(tint, Marquee);
        using (var line = new Pen(violet))
            g.DrawRectangle(line, Marquee);
    }

    void PaintKeys(Bitmap layer, bool on)
    {
        using (var g = Graphics.FromImage(layer))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var ink = new SolidBrush(Hex(0x27283e)))
            using (var format = new StringFormat(StringFormat.GenericTypographic)
                { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var fill = new SolidBrush(frostKey))
            using (var edge = new Pen(Hex(0xcbd0df)))
            using (var normalKey = new Font(uiFamily, D(17), GraphicsUnit.Pixel))
            using (var longKey = new Font(uiFamily, D(14), GraphicsUnit.Pixel))
            using (var narrowKey = new Font(uiFamily, D(12), GraphicsUnit.Pixel))
            {
                foreach (var slot in layout)
                {
                    var r = KeyRect(slot, picker.Size);
                    using (var shape = Round(new Rectangle(r.X + 1, r.Y + 1, r.Width - 3, r.Height - 4), 8))
                    {
                        if (on)
                            g.FillPath(fill, shape);
                        else
                            g.DrawPath(edge, shape);
                    }

                    if (on)
                    {
                        using (var mark = new Pen(violet, 1.45f))
                            g.DrawLines(mark, new[] { new Point(r.Right - 11, r.Top + 7), new Point(r.Right - 9, r.Top + 9), new Point(r.Right - 5, r.Top + 5) });
                    }

                    var font = slot.Title.Length > 2 ? longKey : normalKey;
                    if (g.MeasureString(slot.Title, font, PointF.Empty, format).Width > r.Width - D(5))
                        font = narrowKey;
                    r.Height -= D(3);
                    r.Width -= D(2);
                    g.DrawString(slot.Title, font, ink, r, format);
                }
            }
        }
    }

    void UpdateCount()
    {
        int count = dragging ? layout.Count(k => Hit(KeyRect(k, picker.Size)) ? !subtract : draft.Contains(k.Key)) : draft.Count;
        if (shownCount != count)
        {
            shownCount = count;
            selectedCount.Text = "显示 " + count + " 键";
        }
        if (!dragging) redrawBase = true;
        picker.Invalidate();
    }

    void SetDraft(IEnumerable<int> keys)
    {
        draft = new HashSet<int>(keys);
        UpdateCount();
    }

    void SwitchLayout()
    {
        CommitInterval();
        float scale = hero.Height / 129f;
        int width = Math.Min(Screen.FromControl(this).WorkingArea.Width - 36, (int)(966 * scale));
        int margin = (int)(23 * scale);
        using (var hint = new ToolTip { InitialDelay = 350 })
        using (var dlg = Sheet("自定义键盘", width, (int)(406 * scale)))
        {
            dlg.Name = "KeyboardPicker";
            picker = new Banner
            {
                Name = "Picker",
                Cursor = Cursors.Cross,
                BackColor = Color.White,
                Bounds = new Rectangle(margin, (int)(116 * scale), width - 2 * margin, (int)(271 * scale))
            };
            selectedCount = new Label
            {
                Bounds = new Rectangle(margin, (int)(62 * scale), (int)(142 * scale), (int)(38 * scale)),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = actionFont,
                ForeColor = indigo
            };
            dlg.Controls.AddRange(new Control[] { picker, selectedCount });
            shownCount = -1;
            pickerBase = new Bitmap(picker.Width, picker.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            pickerAdd = new Bitmap(picker.Width, picker.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            pickerRemove = new Bitmap(picker.Width, picker.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            dlg.Disposed += delegate
            {
                pickerBase.Dispose();
                pickerAdd.Dispose();
                pickerRemove.Dispose();
                pickerBase = pickerAdd = pickerRemove = null;
            };
            PaintKeys(pickerAdd, true);
            PaintKeys(pickerRemove, false);
            picker.Paint += DrawPicker;
            picker.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)
                    return;
                origin = end = e.Location;
                subtract = e.Button == MouseButtons.Right;
                dragging = true;
                picker.Capture = true;
                UpdateCount();
            };
            picker.MouseMove += (s, e) =>
            {
                if (dragging && end != e.Location)
                {
                    end = e.Location;
                    UpdateCount();
                }
            };
            picker.MouseUp += (s, e) =>
            {
                if (dragging)
                {
                    end = e.Location;
                    PickKeys();
                }
            };
            picker.MouseCaptureChanged += delegate
            {
                if (!picker.Capture)
                {
                    dragging = false;
                    UpdateCount();
                }
            };
            selectedCount.AccessibleDescription = "左键框选，右键移除";
            hint.SetToolTip(selectedCount, selectedCount.AccessibleDescription);

            var labels = new[]
            {
                "默认",
                "全选",
                "清空",
                "完成"
            };
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = new Cap
                {
                    Text = labels[i],
                    Font = actionFont,
                    BackColor = i == 3 ? pearl : mist,
                    ForeColor = indigo,
                    Bounds = new Rectangle(width - margin - (int)((347 - 84 * i) * scale), (int)(62 * scale), (int)((i == 3 ? 95 : 76) * scale), (int)(38 * scale))
                };
                button.Click += delegate
                {
                    if (index == 0)
                        SetDraft(compact.Keys);
                    if (index == 1)
                        SetDraft(layout.Select(t => t.Key));
                    if (index == 2)
                        SetDraft(new int[0]);
                    if (index == 3)
                        dlg.DialogResult = DialogResult.OK;
                };
                dlg.Controls.Add(button);
            }

            dlg.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                    dlg.DialogResult = DialogResult.Cancel;
            };
            dragging = false;
            SetDraft(visibleKeys == null ? (IEnumerable<int>)compact.Keys : visibleKeys);
            var initialKeys = new HashSet<int>(draft);
            ConfirmEdits(dlg, () => !initialKeys.SetEquals(draft));
            if (ShowSheet(dlg) == DialogResult.OK)
            {
                visibleKeys = new HashSet<int>(draft);
                SendBindings();
                Save();
                ArrangeBoard();
                RefreshDragon();
            }

            picker = null;
            selectedCount = null;
            draft = null;
        }
    }

    void ArrangeBoard()
    {
        SuspendLayout();
        var area = Screen.FromControl(this).WorkingArea;
        float scale = hero.Height / 129f;
        var groups = layout.Where(k => visibleKeys == null ? compact.ContainsKey(k.Key) : visibleKeys.Contains(k.Key)).GroupBy(k => k.Y).OrderBy(g => g.Key).Select(g => g.OrderBy(k => k.X).ToArray()).ToArray();
        int longest = groups.Select(g => g.Length).DefaultIfEmpty(0).Max();
        var compactSelection = groups.SelectMany(g => g).Where(t => compact.ContainsKey(t.Key)).Select(t => compact[t.Key]).ToArray();
        bool local = compactSelection.Length > 0 && compactSelection.Length == groups.Sum(g => g.Length);
        int compactLeft = local ? compactSelection.Min(t => t.Left) : 0;
        int compactSpan = local ? compactSelection.Max(t => t.Right) - compactLeft : 0;
        // Preserve actual column offsets on larger selections. Use the occupied
        // block rather than a fixed key count so a single missing key leaves its slot.
        int left = groups.SelectMany(row => row).Select(k => k.X).DefaultIfEmpty().Min();
        int span = groups.SelectMany(row => row).Select(k => k.X + k.W).DefaultIfEmpty().Max() - left;
        full = !local && longest >= 8 && groups.Length >= 4;
        int logicalWidth = full ? Math.Max(448, 46 + Math.Min(92, span) * 10) : Math.Min(966, Math.Max(448, 42 + 58 * longest));
        if (full && span >= 84)
        {
            logicalWidth = 966;
            left = 0;
            span = 92;
        }

        int width = Math.Min(area.Width, (int)Math.Round(logicalWidth * scale));
        int height = (int)Math.Round((full ? 482 : 209 + Math.Max(1, groups.Length) * 54) * scale);
        int delta = width - Width;
        int x = Math.Max(area.Left, Math.Min(Left - delta / 2, area.Right - width));
        if (!area.IntersectsWith(Bounds) && StartPosition == FormStartPosition.Manual)
            Size = new Size(width, height);
        else
            Bounds = new Rectangle(x, Math.Max(area.Top, Math.Min(Top, area.Bottom - height)), width, height);
        foreach (var c in headerTools)
            c.Left += delta;
        empty.Visible = groups.Length == 0;
        hero.Left = D(23);
        hero.Width = width - 2 * D(23);
        foreach (var entry in caps)
            if (visibleKeys == null ? !compact.ContainsKey(entry.Key) : !visibleKeys.Contains(entry.Key))
                entry.Value.Visible = false;
        {
            for (int row = 0; row < groups.Length; row++)
            {
                var group = groups[row];
                float step = Math.Min(58 * scale, (width - 42 * scale) / group.Length);
                for (int j = 0; j < group.Length; j++)
                {
                    Slot slot = group[j];
                    var key = caps[slot.Key];
                    Rectangle r;
                    if (full)
                    {
                        float quarter = (width - 46 * scale) / Math.Max(1, span);
                        r = new Rectangle((int)Math.Round((slot.X - left) * quarter), (int)Math.Round((slot.Y * 44 + (slot.Y == 0 ? 0 : 7)) * scale), (int)Math.Round(slot.W * quarter - 2 * scale), (int)Math.Round((44 * slot.H - 3) * scale));
                        r.Offset((int)(23 * scale), (int)(194 * scale));
                    }
                    else if (local)
                    {
                        Rectangle c = compact[slot.Key];
                        r = Rectangle.Round(new RectangleF((width - compactSpan * scale) / 2 + (c.X - compactLeft) * scale, (194 + row * 54) * scale, c.Width * scale, c.Height * scale));
                    }
                    else
                        r = Rectangle.Round(new RectangleF((width - step * group.Length) / 2 + j * step + 2 * scale, (194 + row * 54) * scale, step - 4 * scale, 47 * scale));
                    key.Text = !full && slot.X >= 76 ? "N" + slot.Title : slot.Title;
                    key.Font = key.Text.Length > 2 && r.Width < 54 * scale || r.Width < 34 * scale ? smallKey : key.Text.Length > 2 ? actionFont : keyFont;
                    key.Bounds = r;
                    key.Visible = true;
                }
            }
        }

        ResumeLayout();
        Invalidate(true);
    }
}

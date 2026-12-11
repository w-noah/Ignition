// The Mods tab's drawn pieces: the mods as cards or a list (ModGrid), the bar that picks between the two and the
// cards' size (ModViewBar), and a mod's gallery (ModGallery): its cover, then the pictures and videos its README shows.
// Every picture is drawn with rounded corners (ModArt).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Ignition
{
    static class ModArt
    {
        /// <summary>Draws a picture in a box with rounded corners. A wide logo or banner is shown whole on a dark ground;
        /// anything else fills the box, cut to fit, unless <paramref name="whole"/> asks for all of it (a screenshot).
        /// <paramref name="back"/> is what the box sits on: its corners are painted with it, smoothly.</summary>
        public static void Draw(Graphics g, Image img, RectangleF r, float radius, Color back, bool whole = false)
        {
            if (r.Width < 2 || r.Height < 2) return;
            var state = g.Save();
            g.SetClip(r);
            bool wide = img != null && img.Width > img.Height * 2.2f;
            float ra = r.Width / r.Height, ia = img == null ? ra : img.Width / (float)img.Height;
            bool fill = img != null && !wide && (!whole || Math.Abs(ia / ra - 1) < 0.08f);
            if (!fill)
                using (var lg = new LinearGradientBrush(r, Color.FromArgb(24, 24, 28), Color.FromArgb(10, 10, 12), 90f)) g.FillRectangle(lg, r);
            if (img != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float s = fill ? Math.Max(r.Width / img.Width, r.Height / img.Height)
                        : wide ? Math.Min(r.Width * 0.84f / img.Width, r.Height * 0.7f / img.Height)
                        : Math.Min(r.Width / img.Width, r.Height / img.Height);
                float w = img.Width * s, h = img.Height * s;
                g.DrawImage(img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            }
            g.Restore(state);
            Corners(g, r, radius, back);
        }

        /// <summary>Rounds a box already drawn: paints what lies outside its rounded corners with the color behind it.</summary>
        public static void Corners(Graphics g, RectangleF r, float radius, Color back)
        {
            var mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outside = new GraphicsPath(FillMode.Alternate))
            using (var round = Theme.Rounded(r, radius))
            using (var b = new SolidBrush(back))
            {
                outside.AddRectangle(RectangleF.Inflate(r, 1, 1));
                outside.AddPath(round, false);
                g.FillPath(b, outside);
            }
            g.SmoothingMode = mode;
        }

        /// <summary>A play button: a round dark disc with a white triangle.</summary>
        public static void PlayButton(Graphics g, PointF c, float d)
        {
            var mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var disc = new SolidBrush(Color.FromArgb(200, 12, 12, 14))) g.FillEllipse(disc, c.X - d / 2, c.Y - d / 2, d, d);
            using (var ring = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1f, d / 28f))) g.DrawEllipse(ring, c.X - d / 2, c.Y - d / 2, d, d);
            float a = d * 0.2f;
            using (var tri = new SolidBrush(Color.White))
                g.FillPolygon(tri, new[] { new PointF(c.X - a * 0.75f, c.Y - a), new PointF(c.X + a * 1.1f, c.Y), new PointF(c.X - a * 0.75f, c.Y + a) });
            g.SmoothingMode = mode;
        }
    }

    /// <summary>The mods as cards in a grid, or as a list, drawn by this one control (a mod site's browse page): the
    /// picture, then the name, who made it, a short summary, and the category and version; an Installed badge on the
    /// picture. Three sizes.</summary>
    sealed class ModGrid : Control
    {
        readonly Func<ModInfo, Image> picture;
        readonly Func<string, string> installed;
        readonly Func<string, bool> off;
        List<ModInfo> items = new List<ModInfo>();
        int hot = -1;
        bool asList;
        int cardSize = 1;

        public event Action<ModInfo> Picked;

        public ModGrid(Func<ModInfo, Image> picture, Func<string, string> installed, Func<string, bool> off)
        {
            this.picture = picture; this.installed = installed; this.off = off;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
        }

        public List<ModInfo> Items { get => items; set { items = value ?? new List<ModInfo>(); hot = -1; Invalidate(); } }

        /// <summary>One mod a row, the picture at its left, instead of cards.</summary>
        public bool AsList { get => asList; set { asList = value; hot = -1; Invalidate(); } }

        /// <summary>0 small, 1 medium, 2 large.</summary>
        public int CardSize { get => cardSize; set { cardSize = Math.Max(0, Math.Min(2, value)); hot = -1; Invalidate(); } }

        float K => DeviceDpi / 96f * Theme.Zoom;
        int Gap => (int)((asList ? 10 : 16) * K);
        int Pad => (int)(8 * K);
        int Columns(int width) => asList ? 1 : Math.Max(1, (width + Gap) / ((int)(new[] { 180, 240, 330 }[cardSize] * K) + Gap));
        int CardW(int width) { int c = Columns(width); return (width - Gap * (c - 1)) / c; }
        int PictureH(int width) => asList ? (int)(new[] { 56, 80, 112 }[cardSize] * K) : (CardW(width) - 2 * Pad) * 9 / 16;
        int CardH(int width) => asList ? PictureH(width) + 2 * Pad : Pad + PictureH(width) + (int)(114 * K);

        public int HeightFor(int width) { int c = Columns(width), rows = (items.Count + c - 1) / c; return rows == 0 ? 0 : rows * CardH(width) + (rows - 1) * Gap + (int)(4 * K); }

        Rectangle Card(int i)
        {
            int c = Columns(Width), w = CardW(Width), h = CardH(Width);
            return new Rectangle((i % c) * (w + Gap), (i / c) * (h + Gap), w, h);
        }

        int At(Point p) { for (int i = 0; i < items.Count; i++) if (Card(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location);
            if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { if (hot >= 0) { hot = -1; Invalidate(); } base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = At(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left) Picked?.Invoke(items[i]);
        }

        static readonly Font TitleFont = Theme.Pick("Text Bold", 10.5f);
        static readonly Font SmallFont = Theme.Pick("Text Regular", 8.25f);
        static readonly Font BadgeFont = Theme.Pick("Text Bold", 7.5f);

        const TextFormatFlags Line = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = K;
            var tf = Theme.Z(TitleFont); var sf = Theme.Z(SmallFont);
            int ph = PictureH(Width);
            for (int i = 0; i < items.Count; i++)
            {
                var r = Card(i);
                if (!r.IntersectsWith(e.ClipRectangle)) continue;
                var m = items[i];
                bool h = i == hot;
                Color fillColor = h ? Theme.FieldHover : Theme.Field;
                using (var path = Theme.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 8 * k))
                {
                    using (var b = new SolidBrush(fillColor)) g.FillPath(b, path);

                    // the cover, rounded, inside the card
                    var ir = asList ? new Rectangle(r.X + Pad, r.Y + Pad, ph * 16 / 9, ph) : new Rectangle(r.X + Pad, r.Y + Pad, r.Width - 2 * Pad, ph);
                    ModArt.Draw(g, picture(m), ir, 6 * k, fillColor);
                    if (h)
                        using (var veil = new SolidBrush(Color.FromArgb(28, 255, 255, 255)))
                        using (var vp = Theme.Rounded(ir, 6 * k)) g.FillPath(veil, vp);
                    Badge(g, m, ir, k);

                    string meta = string.Join("  ·  ", new[] { m.Category, m.Version != null ? "v" + m.Version.TrimStart('v') : null }.Where(x => !string.IsNullOrEmpty(x)));
                    string summary = m.Summary ?? m.Description ?? "";
                    if (asList)
                    {
                        // beside the picture: the name, who made it with the category and version, then the summary
                        int x = ir.Right + (int)(14 * k), tw = r.Right - (int)(14 * k) - x, y = ir.Y + (int)(1 * k);
                        TextRenderer.DrawText(g, m.Name, tf, new Rectangle(x, y, tw, tf.Height + 2), Theme.Heading, Line);
                        y += tf.Height + (int)(2 * k);
                        string by = string.Join("  ·  ", new[] { m.Author != null ? L.F("by {0}", m.Author) : null, meta }.Where(s => !string.IsNullOrEmpty(s)));
                        TextRenderer.DrawText(g, by, sf, new Rectangle(x, y, tw, sf.Height + 2), Theme.Label, Line);
                        y += sf.Height + (int)(6 * k);
                        int lines = Math.Max(0, (ir.Bottom - y) / sf.Height);
                        if (lines > 0)
                            TextRenderer.DrawText(g, summary, sf, new Rectangle(x, y, tw, lines * sf.Height + (int)(4 * k)), Theme.DialogText, lines == 1 ? Line : Wrap);
                    }
                    else
                    {
                        int pad = (int)(12 * k), y = ir.Bottom + (int)(10 * k), tw = r.Width - 2 * pad;
                        TextRenderer.DrawText(g, m.Name, tf, new Rectangle(r.X + pad, y, tw, tf.Height + 2), Theme.Heading, Line);
                        y += tf.Height + (int)(2 * k);
                        if (m.Author != null)
                            TextRenderer.DrawText(g, L.F("by {0}", m.Author), sf, new Rectangle(r.X + pad, y, tw, sf.Height + 2), Theme.Label, Line);
                        y += sf.Height + (int)(8 * k);
                        // the summary takes the lines that fit above the category line (up to two), never over it
                        int metaY = r.Bottom - pad - sf.Height;
                        int lines = Math.Min(2, Math.Max(0, (metaY - (int)(2 * k) - y) / sf.Height));
                        if (lines > 0)
                            TextRenderer.DrawText(g, summary, sf, new Rectangle(r.X + pad, y, tw, lines * sf.Height), Theme.DialogText, lines == 1 ? Line : Wrap);
                        TextRenderer.DrawText(g, meta, sf, new Rectangle(r.X + pad, metaY, tw, sf.Height + 2), Theme.Label, Line);
                    }

                    using (var pen = new Pen(h ? Theme.Accent : Theme.DialogLine, h ? 1.5f * k : 1f)) g.DrawPath(pen, path);
                }
            }
        }

        /// <summary>Installed / Off / Update, on the picture's corner.</summary>
        void Badge(Graphics g, ModInfo m, Rectangle ir, float k)
        {
            string have = installed(m.Id);
            if (have == null) return;
            bool update = m.Version != null && have != m.Version, isOff = !update && off(m.Id);
            string text = (update ? L.T("Update") : isOff ? L.T("Off") : L.T("Installed")).ToUpperInvariant();
            var bf = Theme.Z(BadgeFont);
            var ts = TextRenderer.MeasureText(text, bf);
            float inset = (asList && cardSize == 0 ? 5 : 8) * k;
            var br = new RectangleF(ir.X + inset, ir.Y + inset, Math.Min(ts.Width + 14 * k, ir.Width - 2 * inset), ts.Height + 6 * k);
            using (var bp = Theme.Rounded(br, br.Height / 2))
            using (var bb = new SolidBrush(update ? Theme.Accent : isOff ? Color.FromArgb(230, 82, 82, 91) : Color.FromArgb(230, 22, 163, 74))) g.FillPath(bb, bp);
            TextRenderer.DrawText(g, text, bf, Rectangle.Round(br), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Grid or list, then the cards' size (small, medium, large): two groups of buttons, as a mod site has.</summary>
    sealed class ModViewBar : Control
    {
        bool asList;
        int cardSize = 1, hot = -1;

        /// <summary>The user picked another view or size.</summary>
        public event Action Changed;
        /// <summary>The pointer is on a button: what it does, for a tooltip.</summary>
        public event Action<string> Hovered;

        public ModViewBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
            AccessibleRole = AccessibleRole.ToolBar;
            AccessibleName = L.T("View");
        }

        public bool AsList { get => asList; set { asList = value; Invalidate(); } }
        public int CardSize { get => cardSize; set { cardSize = Math.Max(0, Math.Min(2, value)); Invalidate(); } }

        float K => DeviceDpi / 96f * Theme.Zoom;
        int B => (int)(30 * K);
        int Gap => (int)(10 * K);

        public override Size GetPreferredSize(Size proposed) => new Size(5 * B + Gap, B);

        // 0 grid, 1 list, 2-4 small, medium, large
        Rectangle Part(int i) => new Rectangle(i < 2 ? i * B : 2 * B + Gap + (i - 2) * B, 0, B, B);

        static string Tip(int i) => i == 0 ? L.T("Grid") : i == 1 ? L.T("List") : i == 2 ? L.T("Small cards") : i == 3 ? L.T("Medium cards") : L.T("Large cards");

        bool Chosen(int i) => i < 2 ? (i == 1) == asList : i - 2 == cardSize;

        int At(Point p) { for (int i = 0; i < 5; i++) if (Part(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location);
            if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Hovered?.Invoke(h >= 0 ? Tip(h) : ""); Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = At(e.Location);
            if (i < 0 || e.Button != MouseButtons.Left || Chosen(i)) return;
            if (i < 2) asList = i == 1; else cardSize = i - 2;
            Invalidate();
            Changed?.Invoke();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = K;
            foreach (var group in new[] { new[] { 0, 1 }, new[] { 2, 3, 4 } })
            {
                var first = Part(group[0]); var last = Part(group[group.Length - 1]);
                var frame = new RectangleF(first.X + 0.5f, 0.5f, last.Right - first.X - 1, B - 1);
                using (var fp = Theme.Rounded(frame, 6 * k))
                {
                    using (var fb = new SolidBrush(Theme.Field)) g.FillPath(fb, fp);
                    var clip = g.Save();
                    g.SetClip(fp, CombineMode.Intersect);
                    foreach (int i in group)
                    {
                        var r = Part(i);
                        Color c = Chosen(i) ? Theme.Accent : hot == i ? Theme.FieldHover : Theme.Field;
                        using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
                    }
                    g.Restore(clip);
                    using (var pen = new Pen(Theme.DialogLine)) g.DrawPath(pen, fp);
                }
                for (int j = 1; j < group.Length; j++)
                    using (var pen = new Pen(Theme.DialogLine)) g.DrawLine(pen, Part(group[j]).X, 1, Part(group[j]).X, B - 2);
            }
            for (int i = 0; i < 5; i++)
            {
                var r = Part(i);
                Color ink = Chosen(i) ? Color.White : hot == i ? Theme.Heading : Theme.Text;
                float cx = r.X + r.Width / 2f, cy = r.Height / 2f;
                using (var b = new SolidBrush(ink))
                {
                    if (i == 0)
                    {
                        float s = 4.5f * k, gap = 1.6f * k;
                        foreach (var (dx, dy) in new[] { (-1, -1), (0, -1), (-1, 0), (0, 0) })
                            using (var p = Theme.Rounded(new RectangleF(cx + dx * (s + gap) + (dx == 0 ? gap / 2 : -gap / 2), cy + dy * (s + gap) + (dy == 0 ? gap / 2 : -gap / 2), s, s), 1 * k)) g.FillPath(b, p);
                    }
                    else if (i == 1)
                    {
                        for (int row = -1; row <= 1; row++)
                        {
                            float y = cy + row * 4.2f * k - 1.2f * k;
                            g.FillRectangle(b, cx - 6.5f * k, y, 2.4f * k, 2.4f * k);
                            g.FillRectangle(b, cx - 2.6f * k, y, 9 * k, 2.4f * k);
                        }
                    }
                    else
                    {
                        float s = new[] { 6f, 9f, 12f }[i - 2] * k;
                        using (var p = Theme.Rounded(new RectangleF(cx - s / 2, cy - s / 2, s, s), 1.5f * k)) g.FillPath(b, p);
                    }
                }
            }
        }
    }

    /// <summary>A mod's gallery: the picture or video picked, big, with arrows to the one before and after, and a strip
    /// of the rest under it. A video shows its thumbnail and plays in the browser.</summary>
    sealed class ModGallery : Control
    {
        readonly Func<string, Image> image;
        List<ModMedia> items = new List<ModMedia>();
        int index, first, hot = None;
        const int None = -10, Main = -1, Prev = -2, Next = -3;

        /// <summary>A video was clicked.</summary>
        public event Action<ModMedia> Play;
        /// <summary>The pointer is on something: what it does, for a tooltip.</summary>
        public event Action<string> Hovered;

        public ModGallery(Func<string, Image> image)
        {
            this.image = image;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
            AccessibleRole = AccessibleRole.Graphic;
        }

        /// <summary>Another mod's gallery: from its first picture.</summary>
        public List<ModMedia> Items { get => items; set { items = value ?? new List<ModMedia>(); index = first = 0; hot = None; Invalidate(); } }

        /// <summary>The same mod's gallery, now read whole: the one shown stays shown.</summary>
        public void Update(List<ModMedia> list)
        {
            var cur = index < items.Count ? items[index] : null;
            items = list ?? new List<ModMedia>();
            int at = cur == null ? -1 : items.FindIndex(x => (x.Video ?? x.Picture) == (cur.Video ?? cur.Picture));
            Pick(Math.Max(0, at));
        }

        float K => DeviceDpi / 96f * Theme.Zoom;
        int Gap => (int)(8 * K);
        int PerRow(int width) => Math.Max(3, Math.Min(6, width / (int)(112 * K)));
        int ThumbW(int width) { int n = PerRow(width); return (width - Gap * (n - 1)) / n; }

        public int HeightFor(int width) => width * 9 / 16 + (items.Count > 1 ? Gap + ThumbW(width) * 9 / 16 : 0);

        Rectangle MainRect => new Rectangle(0, 0, Width, Width * 9 / 16);

        Rectangle Thumb(int i)
        {
            int tw = ThumbW(Width), slot = i - first;
            return new Rectangle(slot * (tw + Gap), MainRect.Bottom + Gap, tw, tw * 9 / 16);
        }

        Rectangle Arrow(bool next)
        {
            var m = MainRect;
            int d = (int)(36 * K), x = next ? m.Right - d - (int)(12 * K) : m.X + (int)(12 * K);
            return new Rectangle(x, m.Y + (m.Height - d) / 2, d, d);
        }

        void Pick(int i)
        {
            if (items.Count == 0) { index = first = 0; Invalidate(); return; }
            index = ((i % items.Count) + items.Count) % items.Count;
            int n = PerRow(Width);
            if (index < first) first = index;
            if (index >= first + n) first = index - n + 1;
            first = Math.Max(0, Math.Min(first, Math.Max(0, items.Count - n)));
            Invalidate();
        }

        int At(Point p)
        {
            if (items.Count > 1 && Arrow(false).Contains(p)) return Prev;
            if (items.Count > 1 && Arrow(true).Contains(p)) return Next;
            if (MainRect.Contains(p)) return Main;
            int n = PerRow(Width);
            if (items.Count > 1)
                for (int i = first; i < Math.Min(items.Count, first + n); i++) if (Thumb(i).Contains(p)) return i;
            return None;
        }

        bool Playable(int at) => at == Main && index < items.Count && items[index].IsVideo;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location);
            if (h != hot)
            {
                bool wasIn = hot != None;
                hot = h;
                Cursor = h == Prev || h == Next || h >= 0 || Playable(h) ? Cursors.Hand : Cursors.Default;
                Hovered?.Invoke(Playable(h) ? L.T("Plays in your browser") : h >= 0 && items[h].IsVideo ? L.T("Video") : "");
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = None; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int at = At(e.Location);
            if (at == Prev) Pick(index - 1);
            else if (at == Next) Pick(index + 1);
            else if (at >= 0) Pick(at);
            else if (Playable(at)) Play?.Invoke(items[index]);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // over the strip, the wheel goes through it
            if (items.Count > PerRow(Width) && e.Y > MainRect.Bottom) { first = Math.Max(0, Math.Min(items.Count - PerRow(Width), first - Math.Sign(e.Delta))); Invalidate(); return; }
            base.OnMouseWheel(e);
        }

        static readonly Font SmallFont = Theme.Pick("Text Bold", 8.25f);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (items.Count == 0) return;
            float k = K;
            var cur = items[Math.Min(index, items.Count - 1)];
            var main = MainRect;

            // the one picked, whole
            ModArt.Draw(g, image(cur.Picture), main, 10 * k, BackColor, true);
            if (cur.IsVideo)
            {
                using (var veil = new SolidBrush(Color.FromArgb(hot == Main ? 40 : 70, 0, 0, 0)))
                using (var vp = Theme.Rounded(main, 10 * k)) g.FillPath(veil, vp);
                ModArt.PlayButton(g, new PointF(main.X + main.Width / 2f, main.Y + main.Height / 2f), Math.Min(main.Height * 0.28f, 76 * k) * (hot == Main ? 1.08f : 1f));
            }

            var sf = Theme.Z(SmallFont);
            if (items.Count > 1)
            {
                // where it is in the gallery, and the arrows while the pointer is on it
                string at = (index + 1) + " / " + items.Count;
                var ts = TextRenderer.MeasureText(at, sf);
                var pr = new RectangleF(main.Right - ts.Width - 26 * k, main.Y + 10 * k, ts.Width + 16 * k, ts.Height + 8 * k);
                using (var pp = Theme.Rounded(pr, pr.Height / 2)) using (var pb = new SolidBrush(Color.FromArgb(180, 12, 12, 14))) g.FillPath(pb, pp);
                TextRenderer.DrawText(g, at, sf, Rectangle.Round(pr), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (hot != None)
                    foreach (bool next in new[] { false, true })
                    {
                        var ar = Arrow(next);
                        bool on = hot == (next ? Next : Prev);
                        using (var ab = new SolidBrush(Color.FromArgb(on ? 230 : 170, 12, 12, 14))) g.FillEllipse(ab, ar);
                        float cx = ar.X + ar.Width / 2f, cy = ar.Y + ar.Height / 2f, a = 5 * k, dx = next ? -a / 2 : a / 2;
                        var pts = next ? new[] { new PointF(cx + dx, cy - a), new PointF(cx + dx + a, cy), new PointF(cx + dx, cy + a) }
                                       : new[] { new PointF(cx + dx, cy - a), new PointF(cx + dx - a, cy), new PointF(cx + dx, cy + a) };
                        using (var pen = new Pen(Color.White, 2f * k) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(pen, pts);
                    }

                // the strip
                int n = PerRow(Width);
                for (int i = first; i < Math.Min(items.Count, first + n); i++)
                {
                    var tr = Thumb(i);
                    ModArt.Draw(g, image(items[i].Picture), tr, 6 * k, BackColor);
                    if (items[i].IsVideo) ModArt.PlayButton(g, new PointF(tr.X + tr.Width / 2f, tr.Y + tr.Height / 2f), Math.Min(tr.Height * 0.45f, 30 * k));
                    if (i != index)
                        using (var dim = new SolidBrush(Color.FromArgb(hot == i ? 0 : 90, Theme.Dialog)))
                        using (var dp = Theme.Rounded(tr, 6 * k)) g.FillPath(dim, dp);
                    using (var pen = new Pen(i == index ? Theme.Accent : hot == i ? Theme.Label : Theme.DialogLine, (i == index ? 2f : 1f) * k))
                    using (var bp = Theme.Rounded(new RectangleF(tr.X + pen.Width / 2, tr.Y + pen.Width / 2, tr.Width - pen.Width, tr.Height - pen.Width), 6 * k)) g.DrawPath(pen, bp);
                }
            }
        }
    }
}

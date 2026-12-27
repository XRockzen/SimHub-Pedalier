using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace User.PedalierDIY
{
    /// <summary>
    /// Palette et composants de l'interface : annexe B du guide de design des plugins SimHub
    /// (SimHub-TeamPace/docs/GUIDE-DESIGN.md). Toute couleur, taille ou forme de la fenêtre vient
    /// d'ici ou de Styles.xaml ; les pages n'en écrivent aucune. Contrôle : tools\check_design.ps1.
    /// </summary>
    internal static class Ui
    {
        // Texte, du plus au moins important
        public static readonly SolidColorBrush Text       = Rgb(0xE8, 0xE9, 0xEC);
        public static readonly SolidColorBrush Muted      = White(166);
        public static readonly SolidColorBrush Faint      = White(128);
        public static readonly SolidColorBrush Ink        = Rgb(0x22, 0x23, 0x28);   // sur un fond clair ou jaune

        // Surfaces et filets : du blanc transparent sur le fond de SimHub, pour suivre son thème
        public static readonly SolidColorBrush Panel      = White(14);
        public static readonly SolidColorBrush HeaderBg   = White(22);
        public static readonly SolidColorBrush Hover      = White(20);
        public static readonly SolidColorBrush Track      = White(40);    // partie vide d'une jauge
        public static readonly SolidColorBrush Line       = White(18);    // entre deux lignes
        public static readonly SolidColorBrush GridLine   = White(26);    // dans un graphique
        public static readonly SolidColorBrush Axis       = White(80);
        public static readonly SolidColorBrush Edge       = White(68);    // autour d'un contrôle

        // Ce qu'on peut utiliser
        public static readonly SolidColorBrush Accent     = Rgb(0x21, 0x96, 0xF3);
        public static readonly SolidColorBrush AccentSoft = Tint(Accent, 38);
        public static readonly SolidColorBrush Link       = Rgb(0x7F, 0xB6, 0xF0);

        // Ce que ça veut dire
        public static readonly SolidColorBrush Green      = Rgb(0x66, 0xBB, 0x6A);   // tout va bien
        public static readonly SolidColorBrush Alert      = Rgb(0xEF, 0x53, 0x50);   // un problème, en forme
        public static readonly SolidColorBrush Amber      = Rgb(0xFF, 0xC8, 0x57);   // modifié, choisi, à surveiller

        // Selon le sujet : couleurs des pédales, comme sur les traces de télémétrie de TeamPace.
        // Seulement en forme (barre, courbe), toujours à côté du nom de la pédale.
        public static Color AxisColor(int axis) { return axis == PedalConfig.AccIndex ? Green.Color : Alert.Color; }
        public static SolidColorBrush AxisBrush(int axis) { return axis == PedalConfig.AccIndex ? Green : Alert; }
        public static string AxisLabel(int axis) { return axis == PedalConfig.AccIndex ? "Accélérateur" : "Frein"; }

        private static SolidColorBrush Rgb(byte r, byte g, byte b) { return Frozen(Color.FromRgb(r, g, b)); }
        private static SolidColorBrush White(byte alpha) { return Frozen(Color.FromArgb(alpha, 255, 255, 255)); }

        public static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static SolidColorBrush Tint(SolidColorBrush b, byte alpha)
        {
            return Frozen(Color.FromArgb(alpha, b.Color.R, b.Color.G, b.Color.B));
        }

        public static Pen Pen(Color c, double width)
        {
            var p = new Pen(Frozen(c), width) { LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }

        // ─── Nombres : toujours à la française, quelle que soit la langue de Windows ───

        public static readonly CultureInfo Fr = new CultureInfo("fr-FR", false);

        public static string Num(double v, int decimals = 0) { return v.ToString("N" + decimals, Fr).Replace("-", "−"); }

        /// <summary>« 55,6 % » : espace insécable avant l'unité, pour ne jamais la séparer du nombre.</summary>
        public static string Unit(double v, int decimals, string unit) { return Num(v, decimals) + "\u00A0" + unit; }

        public static string Pct(double fraction) { return Unit(fraction * 100, 1, "%"); }

        /// <summary>« 1 profil », « 3 profils ».</summary>
        public static string Count(int n, string one, string many) { return n + "\u00A0" + (n < 2 ? one : many); }

        // ─── Texte ───

        public static TextBlock T(string text, double size = 13, Brush fg = null, FontWeight? weight = null)
        {
            return new TextBlock
            {
                Text = text ?? "", FontSize = size, Foreground = fg ?? Text,
                FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        public static TextBlock LinkText(string text, double size, Action click)
        {
            var t = T(text, size, Link);
            t.Cursor = Cursors.Hand;
            t.MouseLeftButtonDown += (s, e) => click();
            return t;
        }

        // ─── Boutons et choix ───

        public static Button Button(string text, Action click, string tooltip = null)
        {
            return Styled(text, click, tooltip, "NavBtn");
        }

        public static Button SmallButton(string text, Action click, string tooltip = null)
        {
            return Styled(text, click, tooltip, "SmallBtn");
        }

        private static Button Styled(string text, Action click, string tooltip, string style)
        {
            var b = new Button { Content = text, ToolTip = tooltip, VerticalAlignment = VerticalAlignment.Center };
            b.SetResourceReference(FrameworkElement.StyleProperty, style);
            ToolTipService.SetShowOnDisabled(b, true);
            b.Click += (s, e) => click();
            return b;
        }

        /// <summary>L'action utile maintenant : bordure d'accent, fond léger.</summary>
        public static void SetOn(Button b, bool on)
        {
            b.BorderBrush = on ? Accent : Edge;
            b.Background  = on ? AccentSoft : Brushes.Transparent;
        }

        /// <summary>Plein accent : une seule fois par écran, pour une proposition du plugin.</summary>
        public static void SetPrimary(Button b)
        {
            b.BorderBrush = b.Background = Accent;
            b.Foreground = Brushes.White;
        }

        public static ToggleButton Switch(Action<bool> set)
        {
            var sw = new ToggleButton { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            sw.SetResourceReference(FrameworkElement.StyleProperty, "SwitchToggle");
            sw.Click += (s, e) => set(sw.IsChecked == true);
            return sw;
        }

        // ─── Page : menu à gauche, un panneau à droite ───

        public static Button TabButton(string text, Action click)
        {
            return Styled(text, click, null, "TabBtn");
        }

        public static void SetTab(Button b, bool on)
        {
            b.BorderBrush = on ? Accent : Brushes.Transparent;
            b.Foreground = on ? Brushes.White : (Brush)Muted;
            b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }

        public static Grid SideMenu(UIElement menu, UIElement content)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(menu);
            Grid.SetColumn(content, 2);
            g.Children.Add(content);
            return g;
        }

        public static RadioButton MenuItem(string title, string group, TextBlock state)
        {
            var line = new DockPanel();
            if (state != null) { DockPanel.SetDock(state, Dock.Right); line.Children.Add(state); }
            line.Children.Add(T(title, 14, Text));
            var b = new RadioButton { Content = line, GroupName = group, Margin = new Thickness(0, 0, 0, 4) };
            b.SetResourceReference(FrameworkElement.StyleProperty, "SideMenuItem");
            return b;
        }

        public static UIElement MenuLine() { return new Border { Height = 1, Background = HeaderBg, Margin = new Thickness(12, 8, 12, 8) }; }

        /// <summary>Titre d'un panneau, et à droite ce qui agit sur toute la page (interrupteur, chiffre clé).</summary>
        public static UIElement PanelTitle(string title, UIElement end, string help = null)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 14), MinHeight = 26 };
            if (end != null) { DockPanel.SetDock(end, Dock.Right); line.Children.Add(end); }
            if (end is Button) ((Button)end).Margin = new Thickness(0);
            var name = Side(T(title, 18, Text, FontWeights.SemiBold));
            if (help != null) name.Children.Add(HelpMark(help));
            line.Children.Add(name);
            return line;
        }

        /// <summary>Ce que dit une page qui n'a rien à montrer : ce qui manque, puis quoi faire.</summary>
        public static TextBlock Empty(string text)
        {
            return new TextBlock { Text = text, FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap, MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 20, 12, 20) };
        }

        public static Border Card(UIElement child, Thickness? padding = null)
        {
            return new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = padding ?? new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 12), Child = child };
        }

        /// <summary>Carte titrée ajoutée à une page ; renvoie où mettre ses lignes.</summary>
        public static StackPanel Section(Panel host, string title, string help = null, int axis = -1)
        {
            var rows = new StackPanel();
            var head = Side();
            head.Margin = new Thickness(0, 0, 0, 4);
            if (axis >= 0) head.Children.Add(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = AxisBrush(axis), Margin = new Thickness(0, 0, 8, 0) });
            head.Children.Add(T(title, 14, Text, FontWeights.SemiBold));
            if (help != null) head.Children.Add(HelpMark(help));
            rows.Children.Add(head);
            host.Children.Add(Card(rows));
            return rows;
        }

        /// <summary>Un réglage : son nom, son contrôle, et ce qui va à droite. Mêmes colonnes partout.</summary>
        public static Grid Row(Panel card, string label, string help, UIElement control, UIElement end = null)
        {
            var g = new Grid { MinHeight = 34 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 440 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = Side(T(label));
            name.VerticalAlignment = VerticalAlignment.Center;
            if (help != null) name.Children.Add(HelpMark(help));
            g.Children.Add(name);
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            if (end != null)
            {
                var f = end as FrameworkElement;
                if (f != null) f.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(end, 2);
                g.Children.Add(end);
            }
            card.Children.Add(g);
            return g;
        }

        public static StackPanel Side(params UIElement[] children)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var c in children) s.Children.Add(c);
            return s;
        }

        public static FrameworkElement HelpMark(string text)
        {
            var mark = new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = Faint, BorderThickness = new Thickness(1), Background = Brushes.Transparent,
                Margin = new Thickness(7, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Help,
                Child = new TextBlock { Text = "?", FontSize = 11, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                ToolTip = new ToolTip { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 320, FontSize = 12 } },
            };
            ToolTipService.SetInitialShowDelay(mark, 100);
            ToolTipService.SetShowDuration(mark, 30000);
            return mark;
        }

        // ─── Icône du menu de gauche de SimHub : deux pédales vues de côté ───
        private static ImageSource _icon;

        public static ImageSource Icon
        {
            get
            {
                if (_icon != null) return _icon;
                var g = new DrawingGroup();
                g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
                Action<Brush, double, Point, Point> line = (b, w, p1, p2) =>
                    g.Children.Add(new GeometryDrawing(null, new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new LineGeometry(p1, p2)));
                line(Text, 2, new Point(3, 21), new Point(21, 21));                 // socle
                line(Alert, 3.2, new Point(6, 20), new Point(10, 5));               // frein, plus large
                line(Green, 2.4, new Point(14, 20), new Point(18, 7));              // accélérateur
                g.Freeze();
                var img = new DrawingImage(g);
                img.Freeze();
                _icon = img;
                return _icon;
            }
        }
    }

    /// <summary>
    /// Tableau du guide : en-tête en 12 sur HeaderBg, lignes de 31 séparées par un filet.
    /// widths : largeur de chaque colonne, 0 = prend la place restante.
    /// </summary>
    internal sealed class Table : Border
    {
        private readonly double[] _widths;
        private readonly StackPanel _rows = new StackPanel();

        public Table(double[] widths, params string[] headers)
        {
            _widths = widths;
            Background = Ui.Panel;
            CornerRadius = new CornerRadius(8);
            Margin = new Thickness(0, 0, 0, 12);
            var head = Cells(headers.Select2(h => (UIElement)Ui.T(h, 12, Ui.Muted)));
            var s = new StackPanel();
            s.Children.Add(new Border { Background = Ui.HeaderBg, CornerRadius = new CornerRadius(8, 8, 0, 0), Child = head });
            s.Children.Add(_rows);
            Child = s;
        }

        public int Count { get { return _rows.Children.Count; } }

        public void Clear() { _rows.Children.Clear(); }

        public Border Add(params UIElement[] cells)
        {
            var row = new Border { Child = Cells(cells), Background = Brushes.Transparent, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, _rows.Children.Count == 0 ? 0 : 1, 0, 0) };
            _rows.Children.Add(row);
            return row;
        }

        private Grid Cells(UIElement[] cells)
        {
            var g = new Grid { MinHeight = 31 };
            foreach (var w in _widths)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w > 0 ? new GridLength(w) : new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < cells.Length; i++)
            {
                var f = cells[i] as FrameworkElement;
                if (f == null) continue;
                f.Margin = new Thickness(12, 0, i == cells.Length - 1 ? 12 : 0, 0);
                Grid.SetColumn(f, i);
                g.Children.Add(f);
            }
            return g;
        }
    }

    internal static class ArrayTools
    {
        public static TOut[] Select2<TIn, TOut>(this TIn[] a, Func<TIn, TOut> f) { return Array.ConvertAll(a, x => f(x)); }
    }

    /// <summary>Jauge de 0 à 100 %, dessinée directement : assez légère pour suivre chaque image de l'écran.</summary>
    internal sealed class Gauge : FrameworkElement
    {
        private readonly Brush _fill;
        private double _value;

        public Gauge(Brush fill, double height)
        {
            _fill = fill;
            Height = height;
            VerticalAlignment = VerticalAlignment.Center;
        }

        public void Set(double fraction)
        {
            if (double.IsNaN(fraction)) fraction = 0;
            fraction = Math.Max(0, Math.Min(1, fraction));
            if (Math.Abs(fraction - _value) < 0.0002) return;
            _value = fraction;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Ui.Track, null, new Rect(0, 0, ActualWidth, ActualHeight), 3, 3);
            double w = _value * ActualWidth;
            if (w >= 1) dc.DrawRoundedRectangle(_fill, null, new Rect(0, 0, w, ActualHeight), Math.Min(3, w / 2), 3);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace User.PedalierDIY
{
    /// <summary>
    /// Construction des pages, d'après le guide de design des plugins SimHub : trois onglets, un menu
    /// à gauche, une page à droite de trois blocs au plus. La logique est dans PedalierControl.cs.
    /// </summary>
    internal sealed partial class PedalierControl
    {
        private const double FormWidth = 860;   // un formulaire ne s'étire pas au-delà

        private sealed class Page
        {
            public RadioButton Item;
            public ScrollViewer View;
            public bool NeedsPedal;
        }

        private sealed class Section
        {
            public string Title;
            public Button Tab;
            public Grid Root, Host;
            public StackPanel Menu = new StackPanel();
            public TextBlock Empty = Ui.Empty("");
            public List<Page> Pages = new List<Page>();
        }

        private readonly List<Section> _sections = new List<Section>();
        private Page _livePage, _coursePage, _linPage, _statePage;
        private readonly Page[] _axisPage = new Page[2];

        // Dernier écran ouvert : on le retrouve en revenant sur le plugin
        private static int _section;
        private static readonly int[] _page = new int[3];

        // Barre du haut et en-tête
        private readonly Ellipse _dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _status = Ui.T("");
        private StackPanel _statusLine;
        private readonly TextBlock _title = Ui.T("", 22, Brushes.White, FontWeights.SemiBold);
        private StackPanel _saveLine;
        private readonly TextBlock _unsavedLbl = Ui.T("Non enregistré : perdu au débranchement", 12, Ui.Amber);
        private Button _saveBtn, _undoBtn;

        // Bas de la fenêtre
        private readonly TextBlock _msg = Ui.T("", 12, Ui.Muted);
        private readonly TextBlock _version = Ui.T("", 11, Ui.Muted);

        // Bandeau de mise à jour
        private Border _banner;
        private readonly TextBlock _bannerTitle = Ui.T("", 14, Brushes.White, FontWeights.SemiBold);
        private readonly TextBlock _bannerNotes = Ui.T("", 12);
        private Button _bannerAction, _bannerLater;

        // Pédales
        private readonly TextBlock[] _menuPct = { Ui.T("", 12, Ui.Muted), Ui.T("", 12, Ui.Muted) };
        private readonly TextBlock[] _livePct = new TextBlock[2], _liveDetail = new TextBlock[2], _liveWarn = new TextBlock[2], _pagePct = new TextBlock[2];
        private readonly Gauge[] _liveGauge = new Gauge[2];
        private readonly CurveEditor[] _curves = new CurveEditor[2];
        private readonly ComboBox[] _curveShape = new ComboBox[2];

        // Calibration
        private readonly Gauge[] _calGauge = new Gauge[2];
        private readonly TextBlock[] _calPct = new TextBlock[2];
        private readonly TextBlock _peakInfo = Ui.T("", 12, Ui.Amber);
        private Button _peakBtn;
        private readonly TextBlock _linMenu = Ui.T("", 12, Ui.Muted), _tareMenu = Ui.T("", 12), _tareWord = Ui.T("", 13, Ui.Muted);
        private readonly ComboBox _linCount = new ComboBox { Height = 26, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBlock _linNow = Ui.T("", 18, Ui.Text, FontWeights.SemiBold), _linWarn = Ui.T("", 12, Ui.Amber);
        private Button _linReset;
        private Table _linTable;
        private ToggleButton _tareSwitch;
        private Border _tareCard;

        // Profils
        private readonly TextBlock _profileMenu = Ui.T("", 12, Ui.Muted);
        private readonly TextBox _profileName = new TextBox { Height = 26, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        private Button _profileSave;
        private Table _profileTable;
        private TextBlock _profileEmpty;

        // Pédalier
        private readonly TextBlock _stateMenu = Ui.T("", 12), _updateMenu = Ui.T("", 12, Ui.Amber);
        private ToggleButton _connectSwitch;
        private readonly ComboBox _portBox = new ComboBox { Height = 26, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBlock _linkInfo = Ui.T("");
        private readonly StackPanel _issues = new StackPanel();
        private Table _sensorTable, _measureTable, _versionTable;
        private Button _measureBtn;
        private readonly TextBlock _updStatus = Ui.T("", 13, Ui.Muted);
        private Button _factoryBtn;

        // ═══════════════════════════ Cadre ═══════════════════════════

        private UIElement BuildLayout()
        {
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/User.PedalierDIY;component/Styles.xaml", UriKind.Relative) });
            var root = new DockPanel { Margin = new Thickness(10), LastChildFill = true };
            Action<UIElement, Dock> dock = (e, d) => { DockPanel.SetDock(e, d); root.Children.Add(e); };

            dock(BuildBanner(), Dock.Top);

            // Barre : les sujets à gauche, l'état du pédalier à droite
            _statusLine = Ui.Side(_dot, _status);
            _statusLine.Background = Brushes.Transparent;
            _statusLine.VerticalAlignment = VerticalAlignment.Center;
            _statusLine.Margin = new Thickness(0, 0, 6, 6);
            var tabs = Ui.Side();
            var bar = new DockPanel();
            DockPanel.SetDock(_statusLine, Dock.Right);
            bar.Children.Add(_statusLine);
            bar.Children.Add(tabs);
            dock(new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 10, 0), Margin = new Thickness(0, 0, 0, 8), Child = bar }, Dock.Top);

            // En-tête : où l'on est, et l'enregistrement, qui porte sur toutes les pages
            _undoBtn = Ui.Button("Annuler", UndoChanges, "Revient aux réglages enregistrés dans le pédalier");
            _saveBtn = Ui.Button("Enregistrer", SaveToDevice, "Garde ces réglages dans le pédalier, même SimHub fermé");
            _undoBtn.Margin = _saveBtn.Margin = new Thickness(8, 0, 0, 0);
            _saveLine = Ui.Side(_unsavedLbl, _undoBtn, _saveBtn);
            _saveLine.VerticalAlignment = VerticalAlignment.Center;
            var head = new DockPanel { MinHeight = 32, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(_saveLine, Dock.Right);
            head.Children.Add(_saveLine);
            head.Children.Add(_title);
            dock(head, Dock.Top);

            // Pied : dernier message à gauche, version à droite
            var foot = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var right = Ui.Side(_version, Ui.T("  ·  ", 11, Ui.Muted), Ui.LinkText("Vérifier les mises à jour", 11, CheckUpdates));
            DockPanel.SetDock(right, Dock.Right);
            foot.Children.Add(right);
            foot.Children.Add(_msg);
            dock(foot, Dock.Bottom);

            var host = new Grid();
            BuildPedals(AddSection(tabs, host, "Pédales"));
            BuildCalibration(AddSection(tabs, host, "Calibration"));
            BuildDevice(AddSection(tabs, host, "Pédalier"));
            root.Children.Add(host);
            foreach (var s in _sections) s.Pages[Math.Min(_page[_sections.IndexOf(s)], s.Pages.Count - 1)].Item.IsChecked = true;
            ShowSection(_section);
            return root;
        }

        private Border BuildBanner()
        {
            _bannerAction = Ui.Button("Installer", BannerAction);
            Ui.SetPrimary(_bannerAction);
            _bannerLater = Ui.Button("Plus tard", () => { Updater.Dismissed = true; RefreshUpdateUi(); });
            _bannerLater.Margin = new Thickness(6, 0, 0, 0);
            var btns = Ui.Side(_bannerAction, _bannerLater);
            btns.VerticalAlignment = VerticalAlignment.Center;
            btns.Margin = new Thickness(12, 0, 0, 0);
            _bannerNotes.TextWrapping = TextWrapping.Wrap;
            _bannerNotes.MaxHeight = 70;
            _bannerNotes.Margin = new Thickness(0, 3, 0, 0);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(_bannerTitle);
            text.Children.Add(_bannerNotes);
            var row = new DockPanel();
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);
            row.Children.Add(text);
            _banner = new Border
            {
                Background = Ui.AccentSoft, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 8), Child = row, Visibility = Visibility.Collapsed,
            };
            return _banner;
        }

        private Section AddSection(Panel tabs, Grid host, string title)
        {
            var s = new Section { Title = title };
            int index = _sections.Count;
            s.Tab = Ui.TabButton(title, () => ShowSection(index));
            tabs.Children.Add(s.Tab);
            s.Host = new Grid();
            s.Host.Children.Add(s.Empty);
            s.Root = Ui.SideMenu(s.Menu, s.Host);
            host.Children.Add(s.Root);
            _sections.Add(s);
            return s;
        }

        private Page AddPage(Section s, string name, TextBlock state, bool needsPedal, UIElement title, StackPanel body)
        {
            var content = new StackPanel();
            content.Children.Add(title);
            content.Children.Add(body);
            var bounded = new Grid { Margin = new Thickness(0, 0, 8, 0) };
            bounded.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = FormWidth });
            bounded.Children.Add(content);
            var p = new Page
            {
                Item = Ui.MenuItem(name, "PedalierDIY" + _sections.IndexOf(s), state),
                View = new ScrollViewer { Content = bounded, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed },
                NeedsPedal = needsPedal,
            };
            int si = _sections.IndexOf(s), pi = s.Pages.Count;
            p.Item.Checked += (o, e) => { _page[si] = pi; UpdatePages(); };
            s.Menu.Children.Add(p.Item);
            s.Host.Children.Add(p.View);
            s.Pages.Add(p);
            return p;
        }

        private void ShowSection(int index)
        {
            _section = index;
            for (int i = 0; i < _sections.Count; i++)
            {
                Ui.SetTab(_sections[i].Tab, i == index);
                _sections[i].Root.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            }
            _title.Text = _sections[index].Title;
            UpdatePages();
        }

        private bool Ready { get { return Link.State == LinkState.Connected && _draft != null; } }

        private bool Shown(Page p) { return p != null && p.View.Visibility == Visibility.Visible && p == _sections[_section].Pages[_page[_section]]; }

        /// <summary>Montre la page choisie, ou pourquoi elle est vide quand elle a besoin du pédalier.</summary>
        private void UpdatePages()
        {
            for (int i = 0; i < _sections.Count; i++)
            {
                var s = _sections[i];
                bool blocked = !Ready && s.Pages[_page[i]].NeedsPedal;
                for (int j = 0; j < s.Pages.Count; j++)
                    s.Pages[j].View.Visibility = j == _page[i] && !blocked ? Visibility.Visible : Visibility.Collapsed;
                s.Empty.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
                s.Empty.Text = Link.State == LinkState.Connected ? "Lecture des réglages du pédalier…"
                             : Link.WantConnected ? "Aucun pédalier connecté. Branchez-le en USB."
                             : "La connexion est coupée. Rétablissez-la dans Pédalier, page Connexion.";
            }
            _lastLive = null;     // la page qui vient de s'ouvrir se dessine sans attendre un mouvement
            UpdateStreamRate();
        }

        // ═══════════════════════════ Pédales ═══════════════════════════

        private void BuildPedals(Section s)
        {
            var live = new StackPanel();
            for (int a = 0; a < 2; a++)
            {
                _livePct[a] = Ui.T("", 18, Ui.Text, FontWeights.SemiBold);
                _liveGauge[a] = new Gauge(Ui.AxisBrush(a), 22);
                _liveDetail[a] = Ui.T("", 12, Ui.Muted);
                _liveDetail[a].ToolTip = "Position : après calibration, linéarisation et zones mortes, avant la courbe de réponse.\nCapteur : valeur brute, avant tout traitement.";
                _liveWarn[a] = Ui.T("", 13, Ui.Amber);
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                DockPanel.SetDock(_livePct[a], Dock.Right);
                top.Children.Add(_livePct[a]);
                top.Children.Add(Ui.T(Ui.AxisLabel(a), 14, Ui.Text, FontWeights.SemiBold));
                _liveDetail[a].Margin = _liveWarn[a].Margin = new Thickness(0, 8, 0, 0);
                var card = new StackPanel();
                foreach (var e in new UIElement[] { top, _liveGauge[a], _liveDetail[a], _liveWarn[a] }) card.Children.Add(e);
                live.Children.Add(Ui.Card(card));
            }
            _livePage = AddPage(s, "En direct", null, true, Ui.PanelTitle("Envoyé au jeu", null), live);

            for (int a = 0; a < 2; a++)
            {
                _pagePct[a] = Ui.T("", 18, Ui.Text, FontWeights.SemiBold);
                _axisPage[a] = AddPage(s, Ui.AxisLabel(a), _menuPct[a], true, Ui.PanelTitle(Ui.AxisLabel(a), _pagePct[a]), BuildAxis(a));
            }
            s.Menu.Children.Add(Ui.MenuLine());

            _profileSave = Ui.SmallButton("Enregistrer", SaveProfile);
            _profileName.TextChanged += (o, e) => UpdateProfileButton();
            _profileName.KeyDown += (o, e) => { if (e.Key == Key.Enter) SaveProfile(); };
            _profileTable = new Table(new double[] { 0, 140, 250 }, "Profil", "Modifié", "");
            _profileEmpty = Ui.Empty("Aucun profil. Donnez un nom à vos réglages actuels pour créer le premier.");
            var body = new StackPanel();
            var card2 = new StackPanel();
            Ui.Row(card2, "Nouveau profil", "Donnez un nom aux réglages actuels. Un nom déjà pris remplace le profil.", _profileName, _profileSave);
            body.Children.Add(Ui.Card(card2));
            body.Children.Add(_profileTable);
            body.Children.Add(_profileEmpty);
            AddPage(s, "Profils", _profileMenu, true, Ui.PanelTitle("Profils", Ui.SmallButton("Importer…", ImportProfile),
                "Un profil garde les courbes, les zones mortes et le filtrage, sur ce PC. La calibration reste celle du pédalier : un profil peut donc servir à un autre pédalier."), body);
        }

        private StackPanel BuildAxis(int a)
        {
            var page = new StackPanel();

            var curve = Ui.Section(page, "Courbe de réponse", null, a);
            var shape = _curveShape[a] = new ComboBox { Height = 26, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            foreach (var n in Curves.Names) shape.Items.Add(n);
            shape.Items.Add("Personnalisée");
            shape.SelectionChanged += (s, e) =>
            {
                if (_suppress || _draft == null || shape.SelectedIndex < 0) return;
                if (shape.SelectedIndex < Curves.Names.Length) ApplyPreset(a, shape.SelectedIndex);
                else ShowCurveShape(a);        // « Personnalisée » s'obtient en déplaçant un point
            };
            var point = Ui.T("", 13, Ui.Muted);
            point.MinWidth = 96;
            Ui.Row(curve, "Forme", null, shape, point);
            var ed = _curves[a] = new CurveEditor(a) { Margin = new Thickness(190, 8, 0, 0) };
            ed.CurveChanged += c => { if (_draft == null) return; _draft.Axis(a).Curve = c; ShowCurveShape(a); OnEdited(); };
            ed.PointShown += t => point.Text = t;
            curve.Children.Add(ed);
            _refreshers.Add(() => { if (_draft != null) ed.Curve = _draft.Axis(a).Curve; ShowCurveShape(a); });

            var dz = Ui.Section(page, "Zones mortes", "Part de la course sans effet. Au début, elle évite un appui fantôme pied levé. À la fin, elle garantit d'atteindre 100 %.");
            SliderRow(dz, "Au début", null, 0, 20, 0.1, c => c.Axis(a).Dzl / 100.0, (c, v) => c.Axis(a).Dzl = (int)Math.Round(v * 100), v => Ui.Unit(v, 1, "%"));
            SliderRow(dz, "À la fin", null, 0, 20, 0.1, c => c.Axis(a).Dzh / 100.0, (c, v) => c.Axis(a).Dzh = (int)Math.Round(v * 100), v => Ui.Unit(v, 1, "%"));

            var filter = Ui.Section(page, "Filtrage");
            SliderRow(filter, "Lissage", "Adoucit les variations. Plus il est long, plus la pédale répond en retard.", 0, 100, 1,
                c => c.Axis(a).Tau, (c, v) => c.Axis(a).Tau = (int)v, v => v == 0 ? "Aucun" : Ui.Unit(v, 0, "ms"));
            SliderRow(filter, "Hystérésis", "Plus petite variation transmise au jeu, sur 4 095. "
                + (a == 0 ? "Au-dessus de 6, la valeur reste figée quand la pédale est immobile." : "Elle fige la valeur quand l'appui est constant."), 0, 50, 1,
                c => c.Axis(a).Hys, (c, v) => c.Axis(a).Hys = (int)v, v => v == 0 ? "Aucune" : Ui.Num(v));
            if (a == PedalConfig.BrkIndex)
            {
                ChoiceRow(filter, "Filtre médian", "Écarte les mesures isolées aberrantes, en comparant chacune à ses voisines.", new[] { 1, 3, 5 }, new[] { "Aucun", "3 mesures", "5 mesures" }, c => c.BrkMed, (c, v) => c.BrkMed = v);
                ChoiceRow(filter, "Mesures par seconde", "320 répond plus vite, 80 donne une valeur plus calme.", new[] { 80, 320 }, new[] { "80", "320" }, c => c.BrkSps, (c, v) => c.BrkSps = v);
            }
            return page;
        }

        private void SliderRow(Panel card, string label, string help, double min, double max, double step, Func<PedalConfig, double> get, Action<PedalConfig, double> set, Func<double, string> fmt)
        {
            var sl = new Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, SmallChange = step, LargeChange = step * 10 };
            var v = Ui.T(fmt(min));
            v.MinWidth = 96;
            sl.ValueChanged += (s, e) =>
            {
                v.Text = fmt(sl.Value);
                if (_suppress || _draft == null) return;
                set(_draft, sl.Value);
                OnEdited();
            };
            _refreshers.Add(() => { sl.Value = _draft == null ? min : get(_draft); v.Text = fmt(sl.Value); });
            Ui.Row(card, label, help, sl, v);
        }

        /// <summary>Deux ou trois choix exclusifs, visibles d'un coup.</summary>
        private void ChoiceRow(Panel card, string label, string help, int[] values, string[] names, Func<PedalConfig, int> get, Action<PedalConfig, int> set)
        {
            var line = Ui.Side();
            line.VerticalAlignment = VerticalAlignment.Center;
            var items = new RadioButton[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                int value = values[i];
                var b = items[i] = new RadioButton { Content = Ui.T(names[i], 12), GroupName = "PedalierDIY " + label, Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 6, 0) };
                b.SetResourceReference(FrameworkElement.StyleProperty, "PageTab");
                b.Checked += (s, e) =>
                {
                    if (_suppress || _draft == null) return;
                    set(_draft, value);
                    OnEdited();
                };
                line.Children.Add(b);
            }
            _refreshers.Add(() =>
            {
                int cur = _draft == null ? -1 : Array.IndexOf(values, get(_draft));
                for (int i = 0; i < items.Length; i++) items[i].IsChecked = i == cur;
            });
            Ui.Row(card, label, help, line);
        }

        // ═══════════════════════════ Calibration ═══════════════════════════

        private void BuildCalibration(Section s)
        {
            // Course : le 0 % et le 100 % de chaque pédale
            var body = new StackPanel();
            for (int i = 0; i < 2; i++)
            {
                int a = i;
                string code = PedalConfig.AxisCode(a);
                int lo = a == 0 ? 0 : -8388607, hi = a == 0 ? 4095 : 8388607;
                var card = Ui.Section(body, Ui.AxisLabel(a), null, a);
                _calGauge[a] = new Gauge(Ui.AxisBrush(a), 14);
                _calPct[a] = Ui.T("");
                _calPct[a].MinWidth = 110;
                Ui.Row(card, "Position actuelle", null, _calGauge[a], _calPct[a]);
                Ui.Row(card, "Pédale relâchée", null, Ui.Side(CalButton("Relever la position", "Position relâchée", "CAL ZERO " + code)),
                    RawBox(Ui.AxisLabel(a) + " relâché", c => c.Axis(a).Min, (c, v) => c.Axis(a).Min = v, lo, hi));
                if (a == 0)
                    Ui.Row(card, "Pédale à fond", "Appuyez contre la butée et maintenez la pédale pendant le relevé.", Ui.Side(CalButton("Relever la position", "Position à fond", "CAL MAX " + code)),
                        RawBox("Accélérateur à fond", c => c.Axis(a).Max, (c, v) => c.Axis(a).Max = v, lo, hi));
                else
                {
                    _peakBtn = Ui.SmallButton("Mesurer un appui de 3 s", StartPeak, "Garde l'appui le plus fort des 3 secondes : inutile de tenir la force");
                    _peakInfo.Margin = new Thickness(6, 0, 0, 0);
                    Ui.Row(card, "Force maximale", "La force qui doit donner 100 %. Tenez-la pendant le relevé, ou mesurez un appui de 3 secondes.",
                        Ui.Side(CalButton("Relever la force", "Force maximale", "CAL MAX " + code), _peakBtn, _peakInfo),
                        RawBox("Force maximale", c => c.Axis(a).Max, (c, v) => c.Axis(a).Max = v, lo, hi));
                }
            }
            _coursePage = AddPage(s, "Course", null, true, Ui.PanelTitle("Course des pédales", null), body);

            // Linéarisation
            _linCount.Items.Add("Aucune correction");
            for (int n = 3; n <= 11; n++) _linCount.Items.Add(n + " points");
            _linCount.SelectionChanged += (o, e) => { if (!_suppress && _linCount.SelectedIndex >= 0) NewLinTable(); };
            _linReset = Ui.SmallButton("Effacer les relevés", NewLinTable, "Remet des points régulièrement espacés");
            _linTable = new Table(new double[] { 0, 150, 150, 110 }, "Pédale à", "Position mesurée", "Écart", "");
            var lin = new StackPanel();
            var card3 = new StackPanel();
            Ui.Row(card3, "Points de repère", null, _linCount, _linReset);
            card3.Children.Add(_linWarn);
            lin.Children.Add(Ui.Card(card3));
            lin.Children.Add(_linTable);
            var linNowName = Ui.T("position actuelle", 12, Ui.Muted);
            linNowName.Margin = new Thickness(0, 3, 8, 0);
            var linNow = Ui.Side(linNowName, _linNow);
            linNow.ToolTip = "Avant correction";
            _linPage = AddPage(s, "Linéarisation", _linMenu, true, Ui.PanelTitle("Linéarisation de l'accélérateur", linNow,
                "La bielle fait tourner l'aimant plus vite en fin de course. Amenez la pédale à chaque angle, mesuré au rapporteur ou avec un gabarit, et relevez sa position : le pédalier corrige l'écart. À refaire après un nouveau relevé de la course."), lin);

            // Zéro automatique du frein
            _tareSwitch = Ui.Switch(on => { if (_draft == null) return; _draft.TareBand = on ? 300 : 0; FillUi(); OnEdited(); });
            _tareWord.Margin = new Thickness(0, 0, 10, 0);
            var card4 = new StackPanel();
            SliderRow(card4, "Écart rattrapé", "Au-delà de cet écart, le zéro ne bouge pas : c'est un appui.", 0.5, 10, 0.5, c => c.TareBand / 100.0, (c, v) => c.TareBand = (int)Math.Round(v * 100), v => Ui.Unit(v, 1, "%"));
            SliderRow(card4, "Après une attente de", null, 0.5, 20, 0.5, c => c.TareMs / 1000.0, (c, v) => c.TareMs = (int)Math.Round(v * 1000), v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "\u00A0s");
            _tareCard = Ui.Card(card4);
            var tare = new StackPanel();
            tare.Children.Add(_tareCard);
            AddPage(s, "Zéro automatique", _tareMenu, true, Ui.PanelTitle("Zéro automatique du frein", Ui.Side(_tareWord, _tareSwitch),
                "Les élastomères reprennent leur forme lentement après un gros freinage. Quand la pédale est relâchée et stable, le pédalier recale son zéro."), tare);
        }

        private Button CalButton(string text, string what, string command)
        {
            return Ui.SmallButton(text, () => CalCommands(what, command));
        }

        private UIElement RawBox(string label, Func<PedalConfig, int> get, Action<PedalConfig, int> set, int min, int max)
        {
            var box = new TextBox { Width = 110, Height = 26, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, ToolTip = "Valeur du capteur à cette position" };
            Action commit = () =>
            {
                if (_suppress || _draft == null) return;
                int v;
                var typed = new string(box.Text.Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace('−', '-');
                if (int.TryParse(typed, out v) && v >= min && v <= max)
                {
                    if (v != get(_draft)) { set(_draft, v); OnEdited(); }
                }
                else Warn(label + " : entrez un nombre entre " + Ui.Num(min) + " et " + Ui.Num(max) + ".");
                box.Text = Ui.Num(get(_draft));
            };
            box.LostFocus += (s, e) => commit();
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) commit(); };
            _refreshers.Add(() => { if (!box.IsKeyboardFocused) box.Text = _draft == null ? "" : Ui.Num(get(_draft)); });
            return box;
        }

        private void RebuildLinRows()
        {
            _linTable.Clear();
            if (_draft == null) return;
            var lin = _draft.Lin;
            int n = lin.Length;
            _suppress = true;
            _linCount.SelectedIndex = n - 2;
            _suppress = false;
            bool valid = _draft.LinValid();
            _linMenu.Text = n == 2 ? "Aucune" : Ui.Count(n, "point", "points");
            _linWarn.Text = valid ? "" : "⚠ Correction ignorée : chaque position doit dépasser la précédente. Relevez à nouveau les points.";
            _linWarn.TextWrapping = TextWrapping.Wrap;
            _linWarn.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            _linReset.Visibility = _linTable.Visibility = n == 2 ? Visibility.Collapsed : Visibility.Visible;
            if (n == 2) return;
            for (int i = 0; i < n; i++)
            {
                double target = i * 100.0 / (n - 1), measured = lin[i] / 100.0, gap = Math.Round(measured - target, 1);
                bool wrong = i > 0 && lin[i] <= lin[i - 1];
                _linTable.Add(Ui.T(Ui.Unit(target, target == Math.Round(target) ? 0 : 1, "%")),
                    Ui.T((wrong ? "⚠ " : "") + Ui.Unit(measured, 1, "%"), 13, wrong ? Ui.Amber : Ui.Text),
                    Ui.T(gap == 0 ? "0" : (gap > 0 ? "+" : "") + Ui.Num(gap, 1), 12, Ui.Muted),
                    CalButton("Relever", "Point à " + Ui.Unit(target, 0, "%"), "CAL LIN " + i));
            }
        }

        // ═══════════════════════════ Pédalier ═══════════════════════════

        private void BuildDevice(Section s)
        {
            // Connexion
            _connectSwitch = Ui.Switch(on => SetConnected(on));
            _portBox.DropDownOpened += (o, e) => FillPorts();
            _portBox.SelectionChanged += (o, e) => ChoosePort();
            FillPorts();
            _linkInfo.TextWrapping = TextWrapping.Wrap;
            var body = new StackPanel();
            var link = Ui.Section(body, "Liaison USB");
            Ui.Row(link, "Connexion", "Coupez-la pour laisser le port à un autre logiciel, comme l'IDE Arduino. Le pédalier continue de fonctionner dans les jeux.", _connectSwitch);
            Ui.Row(link, "Port", "Automatique reconnaît le pédalier sans toucher aux autres appareils.", _portBox);
            Ui.Row(link, "État", null, _linkInfo);
            var factory = Ui.Section(body, "Réglages d'usine");
            _factoryBtn = Ui.SmallButton("Rétablir…", FactoryReset);
            Ui.Row(factory, "Tous les réglages", null, Ui.Side(_factoryBtn));
            AddPage(s, "Connexion", null, false, Ui.PanelTitle("Connexion", null), body);

            // État : d'abord ce qui ne va pas, le détail au clic
            _sensorTable = new Table(new double[] { 0, 220, 170 }, "Capteur", "État", "Mesures par seconde");
            _measureTable = new Table(new double[] { 0, 390 }, "Mesure", "Valeur") { Visibility = Visibility.Collapsed };
            _measureBtn = Ui.SmallButton("Toutes les mesures", () =>
            {
                bool show = _measureTable.Visibility != Visibility.Visible;
                _measureTable.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                Ui.SetOn(_measureBtn, show);
            });
            var state = new StackPanel();
            foreach (var e in new UIElement[] { _issues, _sensorTable, _measureTable }) state.Children.Add(e);
            _statePage = AddPage(s, "État", _stateMenu, true, Ui.PanelTitle("État", _measureBtn), state);

            // Mises à jour
            _versionTable = new Table(new double[] { 0, 130, 130, 170 }, "", "Installée", "Publiée", "");
            var upd = new StackPanel();
            upd.Children.Add(_versionTable);
            _updStatus.TextWrapping = TextWrapping.Wrap;
            upd.Children.Add(_updStatus);
            AddPage(s, "Mises à jour", _updateMenu, false, Ui.PanelTitle("Mises à jour", null,
                "Le plugin s'installe d'abord, puis le pédalier, par son câble USB. Vos réglages enregistrés sont conservés. Si une mise à jour du pédalier échoue, relancez-la : il ne risque rien."), upd);
        }
    }
}

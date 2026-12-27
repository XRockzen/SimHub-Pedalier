using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace User.PedalierDIY
{
    /// <summary>
    /// Éditeur de courbe de réponse : 11 points (entrée 0, 10, ... 100 %), chacun réglable en hauteur
    /// à la souris. Un point mobile montre la position actuelle de la pédale sur la courbe.
    /// </summary>
    internal sealed class CurveEditor : FrameworkElement
    {
        private const double Left = 48, Bottom = 40, Top = 8, Right = 12;
        private int[] _curve = Curves.Linear();
        private int _drag = -1, _hover = -1;
        private readonly Brush _color;
        private readonly Pen _gridPen = Ui.Pen(Ui.GridLine.Color, 1);
        private readonly Pen _axisPen = Ui.Pen(Ui.Axis.Color, 1);
        private readonly Pen _curvePen;
        private readonly Pen _livePen = Ui.Pen(Ui.Ink.Color, 1);
        private double _liveX = double.NaN, _liveY = double.NaN;

        /// <summary>Levé pendant le glissement et au lâcher (courbe modifiée par l'utilisateur).</summary>
        public event Action<int[]> CurveChanged;

        /// <summary>Point survolé ou déplacé : « 50 % → 30 % », ou une chaîne vide.</summary>
        public event Action<string> PointShown;

        public CurveEditor(int axis)
        {
            _color = Ui.AxisBrush(axis);
            _curvePen = Ui.Pen(Ui.AxisColor(axis), 2);
            Height = 320;
            Width = 332;
            HorizontalAlignment = HorizontalAlignment.Left;
            Cursor = Cursors.Hand;
        }

        public int[] Curve
        {
            get { return (int[])_curve.Clone(); }
            set { _curve = (int[])value.Clone(); InvalidateVisual(); }
        }

        /// <summary>Position actuelle : entrée et sortie de 0 à 1 (NaN = pas de point).</summary>
        public void SetLive(double x, double y)
        {
            if (Math.Abs(x - _liveX) < 0.001 && Math.Abs(y - _liveY) < 0.001) return;
            _liveX = x;
            _liveY = y;
            InvalidateVisual();
        }

        private Rect Plot { get { return new Rect(Left, Top, Math.Max(10, ActualWidth - Left - Right), Math.Max(10, ActualHeight - Bottom - Top)); } }

        private Point ToScreen(double x, double y)
        {
            var r = Plot;
            return new Point(r.Left + x * r.Width, r.Bottom - y * r.Height);
        }

        private static FormattedText Label(string text)
        {
            return new FormattedText(text, Ui.Fr, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Ui.Muted, 1.0);
        }

        protected override void OnRender(DrawingContext dc)
        {
            // Toute la surface réagit à la souris, pas seulement les traits
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var r = Plot;
            for (int i = 0; i <= 4; i++)
            {
                double f = i / 4.0;
                var pen = i == 0 ? _axisPen : _gridPen;
                dc.DrawLine(pen, ToScreen(f, 0), ToScreen(f, 1));
                dc.DrawLine(pen, ToScreen(0, f), ToScreen(1, f));
                var lbl = Label((i * 25).ToString());
                dc.DrawText(lbl, new Point(ToScreen(f, 0).X - lbl.Width / 2, r.Bottom + 4));
                dc.DrawText(lbl, new Point(r.Left - lbl.Width - 6, ToScreen(0, f).Y - lbl.Height / 2));
            }
            var xName = Label("Position de la pédale (%)");
            dc.DrawText(xName, new Point(r.Left + (r.Width - xName.Width) / 2, r.Bottom + 21));
            var yName = Label("Envoyé au jeu (%)");
            var at = new Point(2, r.Top + (r.Height + yName.Width) / 2);
            dc.PushTransform(new RotateTransform(-90, at.X, at.Y));
            dc.DrawText(yName, at);
            dc.Pop();

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(ToScreen(0, _curve[0] / 10000.0), false, false);
                for (int i = 1; i < 11; i++) ctx.LineTo(ToScreen(i / 10.0, _curve[i] / 10000.0), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, _curvePen, geo);
            for (int i = 0; i < 11; i++)
            {
                bool on = i == _drag || (_drag < 0 && i == _hover);
                dc.DrawEllipse(on ? Ui.Text : _color, null, ToScreen(i / 10.0, _curve[i] / 10000.0), on ? 6 : 4.5, on ? 6 : 4.5);
            }

            if (!double.IsNaN(_liveX))
            {
                var p = ToScreen(Math.Max(0, Math.Min(1, _liveX)), Math.Max(0, Math.Min(1, _liveY)));
                dc.DrawEllipse(Ui.Amber, _livePen, p, 5.5, 5.5);
            }
        }

        private int NearestPoint(Point pos)
        {
            var r = Plot;
            int i = (int)Math.Round((pos.X - r.Left) / r.Width * 10);
            return i < 0 || i > 10 ? -1 : i;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(this);
            int i = NearestPoint(pos);
            if (i < 0) return;
            _drag = i;
            CaptureMouse();
            MoveTo(pos);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag >= 0) { MoveTo(e.GetPosition(this)); return; }
            Show(NearestPoint(e.GetPosition(this)));
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if (_drag < 0) Show(-1);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_drag < 0) return;
            _drag = -1;
            ReleaseMouseCapture();
            InvalidateVisual();
            Raise();
        }

        private void MoveTo(Point pos)
        {
            var r = Plot;
            double y = (r.Bottom - pos.Y) / r.Height;
            int v = (int)Math.Round(Math.Max(0, Math.Min(1, y)) * 200) * 50;   // pas de 0,5 %
            bool changed = v != _curve[_drag];
            _curve[_drag] = v;
            _hover = -1;
            Show(_drag);
            if (changed) Raise();
        }

        private void Show(int i)
        {
            if (i == _hover) return;
            _hover = i;
            InvalidateVisual();
            var h = PointShown;
            if (h != null) h(i < 0 ? "" : Ui.Unit(i * 10, 0, "%") + " → " + Ui.Pct(_curve[i] / 10000.0));
        }

        private void Raise()
        {
            var h = CurveChanged;
            if (h != null) h(Curve);
        }
    }
}

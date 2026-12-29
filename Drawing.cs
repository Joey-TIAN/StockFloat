using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StockFloat
{
    internal sealed partial class Desk
    {
        DrawingContext canvas;
        static readonly Typeface Normal = new Typeface("Segoe UI, Microsoft YaHei UI");
        static readonly Typeface Bold = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly Typeface Heavy = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        static SolidColorBrush Hex(int color)
        {
            var b = new SolidColorBrush(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color));
            b.Freeze();
            return b;
        }
        static SolidColorBrush Fade(SolidColorBrush b, double opacity)
        {
            var c = b.Color;
            c.A = (byte)Math.Round(c.A*opacity);
            var result = new SolidColorBrush(c);
            result.Freeze();
            return result;
        }
        static readonly SolidColorBrush[] Night = {
            Hex(0x101920), Hex(0xf1f6f9), Hex(0x96acb9), Hex(0x66e2db), Hex(0xff7986), Hex(0x52d8a0),
            Hex(0xf6c273), Hex(0xaf9afa), Hex(0x71b9ff), Hex(0x1c2c36)
        };
        static readonly SolidColorBrush[] Day = {
            Hex(0xf7fbfc), Hex(0x142432), Hex(0x536a79), Hex(0x007e81), Hex(0xc52e46), Hex(0x008652),
            Hex(0xb66900), Hex(0x7754ce), Hex(0x2567b2), Hex(0xe5eff4)
        };
        static readonly SolidColorBrush[] Clear = {
            Hex(0xffffff), Hex(0x04070a), Hex(0x26343b), Hex(0x005558), Hex(0x9e1027), Hex(0x005733),
            Hex(0x744000), Hex(0x532799), Hex(0x103b76), Hex(0xf7fbfc)
        };
        static readonly SolidColorBrush Keyline = Fade(Hex(0xffffff),.91);
        static readonly SolidColorBrush HoverSurface = Fade(Hex(0x808080),1.0/255);
        bool ClearMode { get { return page=="home" && opt.Alpha<=45; } }
        SolidColorBrush[] Palette { get { return ClearMode ? Clear : opt.Light ? Day : Night; } }
        SolidColorBrush Base { get { return Palette[0]; } }
        SolidColorBrush Ink { get { return Palette[1]; } }
        SolidColorBrush Muted { get { return Palette[2]; } }
        SolidColorBrush Accent { get { return Palette[3]; } }
        SolidColorBrush Up { get { return Palette[opt.GreenUp ? 5 : 4]; } }
        SolidColorBrush Down { get { return Palette[opt.GreenUp ? 4 : 5]; } }
        SolidColorBrush Gold { get { return Palette[6]; } }
        SolidColorBrush Violet { get { return Palette[7]; } }
        SolidColorBrush Blue { get { return Palette[8]; } }
        SolidColorBrush Card { get { return Palette[9]; } }
        SolidColorBrush Tint(double n) { return Fade(Ink, n); }
        SolidColorBrush Direction(double v) { return v > 0 ? Up : v < 0 ? Down : Muted; }
        SolidColorBrush Gain(Quote q) { return Trading.Traded(q) && q.Previous>0 ? Direction(q.Price-q.Previous) : Muted; }
        static string Percent(Quote q)
        {
            if (!Trading.Traded(q) || q.Previous<=0) return "—";
            return ((q.Price/q.Previous-1)*100).ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+"%";
        }
        static string Fmt(string code)
        {
            return code != null && (code.StartsWith("sh5") || code.StartsWith("sz1")) ? "F3" : "F2";
        }
        static string Px(string code, double value)
        {
            return value > 0 ? value.ToString(Fmt(code),CultureInfo.InvariantCulture) : "—";
        }
        static string Price(Quote q) { return Trading.Traded(q) ? Px(q.Symbol,q.Price) : "—"; }
        string NameOf(Ticker t)
        {
            if (t.Last!=null && !string.IsNullOrEmpty(t.Last.Name)) return t.Last.Name;
            Security item;
            return catalog.Items.TryGetValue(t.Code,out item) ? item.Name : t.Code.Substring(2);
        }
        static string CodeText(string code)
        {
            return code.Substring(0,2).ToUpperInvariant() + " " + code.Substring(2);
        }
        void Box(double x,double y,double w,double h,double r,Brush brush)
        {
            if (w>0 && h>0) canvas.DrawRoundedRectangle(brush,null,new Rect(x,y,w,h),r,r);
        }
        void Dot(double x,double y,double r,Brush brush)
        {
            canvas.DrawEllipse(brush,null,new Point(x,y),r,r);
        }
        static Pen Stroke(Brush color, double size)
        {
            var p = new Pen(color,size);
            p.StartLineCap = p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            return p;
        }
        void Line(double x,double y,double x2,double y2,Brush brush,double size=1,bool dashed=false)
        {
            Pen p = Stroke(brush,size);
            if (dashed) p.DashStyle = new DashStyle(new double[]{3,4},0);
            canvas.DrawLine(p,new Point(x,y),new Point(x2,y2));
        }
        void PathLine(Brush brush, double size, params double[] coords)
        {
            var path = new StreamGeometry();
            using(var g = path.Open())
            {
                g.BeginFigure(new Point(coords[0],coords[1]),false,false);
                for(int i=2;i<coords.Length;i+=2) g.LineTo(new Point(coords[i],coords[i+1]),true,true);
            }
            canvas.DrawGeometry(null,Stroke(brush,size),path);
        }
        double Txt(string s, double x, double y, double size, Brush color, bool bold=false, int align=0, double limit=0, bool heavy=false)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            var f = new FormattedText(s,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,
                heavy ? Heavy : bold ? Bold : Normal, size,color,VisualTreeHelper.GetDpi(face).PixelsPerDip);
            if (limit>0 && f.Width>limit)
            {
                f.MaxTextWidth=limit; f.MaxLineCount=1; f.Trimming=TextTrimming.CharacterEllipsis;
            }
            double left = align < 0 ? x-f.Width : align>0 ? x-f.Width/2 : x;
            var origin=new Point(Math.Round(left),Math.Round(y-f.Height/2));
            // A light outer edge keeps the near-black glyphs legible across a dark desktop too.
            if (ClearMode && color!=Base)
                canvas.DrawGeometry(Keyline,Stroke(Keyline,bold ? 2.2 : 1.6),f.BuildGeometry(origin));
            canvas.DrawText(f,origin);
            return f.Width;
        }
        bool Zone(double x,double y,double w,double h, Action run, string help=null, Cursor cursor=null)
        {
            var r = new Rect(x,y,w,h);
            hits.Add(new Hit{ Box=r,Run=run,Help=help,Cursor=cursor ?? (run==null ? Cursors.Arrow : Cursors.Hand) });
            return r.Contains(mouse);
        }
        void IconButton(string which, double cx, double cy, Action run, string hint, bool active=false, bool disabled=false)
        {
            bool hover = !disabled && Zone(cx-14,cy-14,28,28,run,hint);
            Brush color = disabled ? Tint(.17) : active ? Accent : hover ? Ink : Muted;
            if (ClearMode) Dot(cx,cy,11.5,Fade(Base,hover ? .98 : .78));
            else if (hover) Box(cx-13,cy-13,26,26,7,Tint(.09));
            canvas.PushTransform(new TranslateTransform(cx,cy));
            switch (which)
            {
                case "pin":
                    PathLine(color,1.5,-4,-6,4,-6);
                    PathLine(color,1.5,-3,-6,-3,-1,-6,2,6,2,3,-1,3,-6);
                    Line(0,2,0,7,color,1.6);
                    break;
                case "settings":
                    Line(-7,-4,7,-4,color,1.5);
                    Line(-7,4,7,4,color,1.5);
                    canvas.DrawEllipse(Base,Stroke(color,1.5),new Point(-2,-4),2.25,2.25);
                    canvas.DrawEllipse(Base,Stroke(color,1.5),new Point(3,4),2.25,2.25);
                    break;
                case "mini":
                    canvas.DrawRoundedRectangle(null,Stroke(color,1.4),new Rect(-7,-5.5,14,11),2,2);
                    Box(-4,1,8,2,1,color);
                    break;
                case "expand":
                    PathLine(color,1.5,1,-6,6,-6,6,-1);
                    PathLine(color,1.5,-6,1,-6,6,-1,6);
                    Line(-6,6,6,-6,color,1.3);
                    break;
                case "hide":
                    PathLine(color,1.5,-7,-1,-4,2,0,3,4,2,7,-1);
                    Line(-4,2,-6,5,color,1.5);
                    Line(4,2,6,5,color,1.5);
                    Line(0,3,0,6,color,1.5);
                    break;
                case "back": PathLine(color,1.7,2,-6,-4,0,2,6); break;
                case "up": PathLine(color,1.6,-5,2,0,-3,5,2); break;
                case "down": PathLine(color,1.6,-5,-2,0,3,5,-2); break;
                case "remove":
                    Line(-4,-4,4,4,color,1.6); Line(4,-4,-4,4,color,1.6); break;
            }
            canvas.Pop();
        }
        void Choice(string label,double x,double y,double width,bool selected,Action run,string tipText=null)
        {
            bool hover = Zone(x,y,width,26,run,tipText);
            if (selected || hover) Box(x,y,width,26,6,selected ? Fade(Accent,.15) : Tint(.07));
            Txt(label,x+width*.5,y+13,12.5,selected ? Accent : hover ? Ink : Muted,true,1);
        }
        void Button(string text, double x, double y, double w, double h, Action run, bool filled=false)
        {
            bool hover = Zone(x,y,w,h,run);
            Box(x,y,w,h,7,filled ? Fade(Accent,hover ? 1 : .9) : Tint(hover ? .12 : .065));
            Txt(text,x+w*.5,y+h/2,13,filled ? Base : Ink,true,1);
        }
        void Paint(DrawingContext dc)
        {
            hits.Clear();
            double radius = Mini ? 11 : 15;
            var rect = new Rect(.5,.5,Width-1,Height-1);
            // Layered Windows skip mouse hits on pixels whose alpha is exactly 0.
            if (HoverHidden)
            {
                dc.DrawRoundedRectangle(HoverSurface,null,rect,radius,radius);
                return;
            }
            canvas = dc;
            double alpha = page == "home" ? Math.Max(1.0/255,opt.Alpha*.01) : Math.Max(.96, opt.Alpha*.01);
            canvas.DrawRoundedRectangle(Fade(Base,alpha),new Pen(Fade(Ink,alpha*.13),1),rect,radius,radius);
            // Fade the whole foreground together, including text outlines. Keep drawing hit zones at 0%.
            bool fadeContent = page=="home" && opt.ContentAlpha<100;
            if (fadeContent) canvas.PushOpacity(opt.ContentAlpha*.01);
            if (page == "settings") SettingsPane();
            else if (page == "advice") AdvicePane();
            else if (page == "list") ListPane();
            else if (Mini) MiniPane();
            else Dashboard();
            if (flash != null && !Mini)
            {
                Box(32,Height-54,Width-64,36,9,Card);
                Txt(flash,Width/2,Height-36,13,Ink,true,1,Width-72);
            }
            if (fadeContent) canvas.Pop();
            canvas = null;
        }
    }
}

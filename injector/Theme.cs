using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Dasd {
internal static class DpiSetup {
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    internal static float SystemScale {
        get { try { return GetDpiForSystem()/96f; } catch(EntryPointNotFoundException) { return 1f; } }
    }
    [StructLayout(LayoutKind.Sequential)] internal struct SuggestedBounds { public int Left,Top,Right,Bottom; }
}
internal sealed class Theme : IDisposable {
    readonly Image artwork,brand,gameIcon;
    static readonly Color White=Color.FromArgb(242,242,245), Muted=Color.FromArgb(164,165,173);
    static readonly TextFormatFlags Single=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsClipping;
    internal Theme() { artwork=Asset("artwork.png"); brand=Asset("brand.png"); gameIcon=Asset("samp-icon.png"); }
    static Image Asset(string name) {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var source=Image.FromStream(stream)) return new Bitmap(source);
    }
    internal static Rectangle Rect(float x,float y,float w,float h,float s) {
        return Rectangle.FromLTRB((int)Math.Round((x-50)*s),(int)Math.Round((y-19)*s),(int)Math.Round((x+w-50)*s),(int)Math.Round((y+h-19)*s));
    }
    internal static GraphicsPath Rounded(RectangleF r,float radius) {
        var path=new GraphicsPath(); float d=Math.Min(Math.Min(r.Width,r.Height),2*radius);
        if(d<=0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X,r.Y,d,d,180,90); path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); path.AddArc(r.X,r.Bottom-d,d,d,90,90); path.CloseFigure(); return path;
    }
    static void Surface(Graphics g,Rectangle bounds,float radius,Color fill,Color border,float stroke) {
        var r=new RectangleF(bounds.X+stroke*.5f,bounds.Y+stroke*.5f,bounds.Width-stroke,bounds.Height-stroke);
        using(var shape=Rounded(r,radius)) {
            using(var brush=new SolidBrush(fill)) g.FillPath(brush,shape);
            if(border.A!=0) using(var pen=new Pen(border,stroke)) g.DrawPath(pen,shape);
        }
    }
    static void Label(Graphics g,string text,Rectangle bounds,float size,FontStyle weight,Color color,TextFormatFlags extra) {
        using(var font=new Font("Segoe UI",Math.Max(9,size),weight,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,text,font,bounds,color,Single|extra);
    }
    internal void PaintFrame(Graphics g,Size size,Snapshot state,bool error) {
        float s=size.Width/1566f,stroke=Math.Max(1f,1.2f*s);
        g.Clear(Color.FromArgb(5,5,7)); g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic; g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        var saved=g.Save();
        using(var shape=Rounded(new RectangleF(0,0,size.Width-1,size.Height-1),48*s)) g.SetClip(shape);
        g.DrawImage(artwork,new Rectangle(Point.Empty,size));
        // Rebuild the sidebar, every panel and every label at the current physical resolution.
        using(var brush=new SolidBrush(Color.FromArgb(10,10,12))) g.FillRectangle(brush,0,0,120*s,size.Height);
        using(var pen=new Pen(Color.FromArgb(45,45,50),stroke)) g.DrawLine(pen,120*s,0,120*s,size.Height);
        Rectangle badge=Rect(68,342,98,98,s);
        using(var brush=new SolidBrush(Color.FromArgb(246,246,246))) g.FillEllipse(brush,badge);
        g.DrawImage(brand,Rect(86,350,62,78,s));
        Label(g,"ELIGE EN DONDE INYECTAR",Rect(250,55,700,42,s),28*s,FontStyle.Bold,White,TextFormatFlags.Left);
        Label(g,"INFORMACIÓN",Rect(1050,55,380,42,s),28*s,FontStyle.Bold,White,TextFormatFlags.Left);
        Surface(g,Rect(215,108,570,168,s),18*s,Color.FromArgb(20,20,24),Color.FromArgb(44,44,49),stroke);
        Surface(g,Rect(237,144,526,91,s),12*s,Color.FromArgb(32,32,37),Color.FromArgb(68,43,50),stroke);
        using(var brush=new SolidBrush(Color.FromArgb(181,35,54))) g.FillRectangle(brush,Rect(237,163,4,53,s));
        Surface(g,Rect(257,165,47,47,s),8*s,Color.FromArgb(16,16,20),Color.FromArgb(73,73,80),stroke);
        g.DrawImage(gameIcon,Rect(263,171,35,35,s));
        Label(g,"SA:MP",Rect(324,158,310,32,s),25*s,FontStyle.Bold,White,TextFormatFlags.Left);
        Label(g,"Grand Theft Auto: San Andreas",Rect(324,192,370,25,s),17*s,FontStyle.Regular,Muted,TextFormatFlags.Left);
        using(var pen=new Pen(Color.FromArgb(225,102,117),Math.Max(1.8f,2*s))) {
            var a=Rect(716,179,24,22,s);
            g.DrawLines(pen,new[]{new PointF(a.Left,a.Top+a.Height*.5f),new PointF(a.Left+a.Width*.36f,a.Bottom),new PointF(a.Right,a.Top)});
        }
        Surface(g,Rect(1002,108,525,204,s),18*s,Color.FromArgb(247,20,20,24),Color.FromArgb(58,58,64),stroke);
        Surface(g,Rect(1028,138,473,59,s),10*s,Color.FromArgb(32,32,38),Color.FromArgb(46,46,53),stroke);
        Surface(g,Rect(1028,219,473,59,s),10*s,Color.FromArgb(32,32,38),Color.FromArgb(46,46,53),stroke);
        Label(g,"Versión",Rect(1051,145,155,44,s),21*s,FontStyle.Regular,Muted,TextFormatFlags.Left);
        Label(g,"1.8.6",Rect(1265,145,210,44,s),21*s,FontStyle.Bold,White,TextFormatFlags.Right);
        Label(g,"Estado",Rect(1051,227,140,42,s),21*s,FontStyle.Regular,Muted,TextFormatFlags.Left);
        Color status=error?Color.FromArgb(249,133,145):state.Ready||state.Loaded?Color.FromArgb(126,224,169):Color.FromArgb(232,201,133);
        Surface(g,Rect(1210,230,270,36,s),7*s,Color.FromArgb(19,status),Color.FromArgb(50,status),stroke);
        Label(g,state.Status,Rect(1220,230,250,36,s),18*s,FontStyle.Bold,status,TextFormatFlags.HorizontalCenter);
        using(var font=new Font("Segoe UI",Math.Max(10,21*s),FontStyle.Regular,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,state.Message,font,Rect(247,313,510,230,s),error?Color.FromArgb(249,155,165):Muted,
                TextFormatFlags.NoPadding|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.PreserveGraphicsClipping);
        g.Restore(saved);
        using(var border=Rounded(new RectangleF(.5f,.5f,size.Width-1,size.Height-1),48*s))
        using(var pen=new Pen(Color.FromArgb(62,62,68),stroke)) g.DrawPath(pen,border);
    }
    internal static void PaintButton(Graphics g,Rectangle bounds,string symbol,bool enabled,bool hover,bool pressed,bool focus) {
        bool main=symbol=="INJECT"; float s=main?bounds.Height/88f:bounds.Height/44f;
        float stroke=Math.Max(1f,s*1.25f);
        Color fill,border,foreground;
        if(main) {
            fill=!enabled?Color.FromArgb(57,28,35):pressed?Color.FromArgb(116,25,41):hover?Color.FromArgb(193,40,62):Color.FromArgb(164,30,50);
            border=!enabled?Color.FromArgb(103,53,65):Color.FromArgb(227,78,100);
            foreground=!enabled?Color.FromArgb(196,175,182):Color.White;
        } else {
            fill=pressed?Color.FromArgb(52,31,38):hover?(symbol=="X"?Color.FromArgb(152,34,51):Color.FromArgb(53,53,61)):Color.FromArgb(26,26,32);
            border=hover?Color.FromArgb(120,78,91):Color.FromArgb(57,57,66); foreground=Color.FromArgb(235,235,240);
        }
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Surface(g,bounds,(main?11:8)*s,fill,border,stroke);
        if(main) {
            var text=bounds; text.Y+=pressed?Math.Max(1,(int)s):0;
            Label(g,"INJECT",text,31*s,FontStyle.Bold,foreground,TextFormatFlags.HorizontalCenter);
        } else {
            float cx=bounds.Left+bounds.Width*.5f,cy=bounds.Top+bounds.Height*.5f;
            float a=Math.Max(4,bounds.Width*.18f);
            using(var pen=new Pen(foreground,Math.Max(1.6f,2*s))) {
                if(symbol=="X") { g.DrawLine(pen,cx-a,cy-a,cx+a,cy+a); g.DrawLine(pen,cx-a,cy+a,cx+a,cy-a); }
                else g.DrawLine(pen,cx-a,cy+2*s,cx+a,cy+2*s);
            }
        }
        if(focus) {
            var r=Rectangle.Inflate(bounds,-Math.Max(3,(int)(4*s)),-Math.Max(3,(int)(4*s)));
            using(var shape=Rounded(r,6*s)) using(var pen=new Pen(Color.FromArgb(235,200,210),stroke)) { pen.DashStyle=DashStyle.Dot; g.DrawPath(pen,shape); }
        }
    }
    public void Dispose() { artwork.Dispose(); brand.Dispose(); gameIcon.Dispose(); }
}
}

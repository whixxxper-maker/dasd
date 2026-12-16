using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("DASD Injector")]
[assembly: AssemblyDescription("Carga DASD.dll únicamente en GTA San Andreas / SA:MP")]
[assembly: AssemblyVersion("1.8.11.0")]
namespace Dasd {
internal static class Program {
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==2 && args[0]=="--prepare") {
            try { Payload.Prepare(); File.WriteAllText(args[1],"Recursos preparados en: "+Payload.DirectoryPath); return 0; }
            catch(Exception e) { File.WriteAllText(args[1],e.ToString()); return 1; }
        }
        if(args.Length==2 && args[0]=="--preview") {
            using(var form=new MainForm(false)) form.SavePreview(args[1]);
            return 0;
        }
        if(args.Length==2 && args[0]=="--probe") {
            var state=Loader.Probe(); File.WriteAllText(args[1],state.Status+"\r\n"+state.Message+"\r\nReady="+state.Ready);
            return state.Ready?0:2;
        }
        bool first;
        using(var mutex=new Mutex(true,"Local\\DASD.Injector.1",out first)) {
            if(!first) { MessageBox.Show("El cargador ya está abierto.","DASD",MessageBoxButtons.OK,MessageBoxIcon.Information); return 1; }
            try { Payload.Prepare(); Application.Run(new MainForm(true)); return 0; }
            catch(Exception e) { Loader.Log(e.ToString()); MessageBox.Show(Loader.Explain(e),"DASD",MessageBoxButtons.OK,MessageBoxIcon.Error); return 1; }
            finally { mutex.ReleaseMutex(); }
        }
    }
}
internal sealed class PanelButton : Control, IButtonControl {
    bool hover,pressed;
    internal string Symbol="INJECT";
    public DialogResult DialogResult { get; set; }
    public void NotifyDefault(bool value) { Invalidate(); }
    public void PerformClick() { if(Enabled && Visible) OnClick(EventArgs.Empty); }
    internal PanelButton() {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable|ControlStyles.StandardClick|ControlStyles.Opaque,true);
        BackColor=Color.Black; Cursor=Cursors.Hand; TabStop=true; AccessibleRole=AccessibleRole.PushButton;
    }
    protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover=false; pressed=false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { pressed=true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed=false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { pressed=false; Invalidate(); base.OnMouseCaptureChanged(e); }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) {
        var form=Parent as MainForm;
        if(form!=null) form.PaintButtonBackground(e.Graphics,Bounds); else e.Graphics.Clear(Color.Black);
        Theme.PaintButton(e.Graphics,ClientRectangle,Symbol,Enabled,hover,pressed,Focused&&ShowFocusCues);
    }
    protected override void OnEnabledChanged(EventArgs e) { hover=false; pressed=false; base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { pressed=false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) {
        if(e.KeyCode==Keys.Space) { pressed=true; Invalidate(); e.Handled=true; e.SuppressKeyPress=true; }
        else if(e.KeyCode==Keys.Enter) { PerformClick(); e.Handled=true; e.SuppressKeyPress=true; }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e) {
        if(e.KeyCode==Keys.Space && pressed) { pressed=false; Invalidate(); PerformClick(); e.Handled=true; }
        base.OnKeyUp(e);
    }
}
internal sealed class MainForm : Form {
    readonly Theme theme;
    readonly PanelButton inject=new PanelButton(), exit=new PanelButton {Symbol="X"}, minimize=new PanelButton {Symbol="-"};
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly Func<int,Action<string>,Task> load;
    Bitmap surface;
    Snapshot state=new Snapshot("COMPROBANDO","Buscando GTA San Andreas…");
    bool busy,probing,error,closeConfirmed;
    int failedPid=-1;
    public MainForm(bool monitor) : this(monitor,(pid,progress)=>Task.Run(()=>Loader.Inject(pid,progress))) { }
    internal MainForm(bool monitor,Func<int,Action<string>,Task> loadOperation) {
        load=loadOperation; theme=new Theme();
        Text="DASD Injector"; AccessibleName="DASD Injector"; FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None; StartPosition=FormStartPosition.CenterScreen;
        DoubleBuffered=true; BackColor=Color.Black;
        float dpi=DpiSetup.SystemScale;
        int width=Math.Min((int)Math.Round(1100*dpi),Screen.PrimaryScreen.WorkingArea.Width-48);
        width=Math.Min(width,(int)((Screen.PrimaryScreen.WorkingArea.Height-48)*1566.0/804));
        ClientSize=new Size(width,(int)Math.Round(width*804.0/1566));
        inject.AccessibleName="INJECT — cargar DASD en GTA"; exit.AccessibleName="Cerrar"; minimize.AccessibleName="Minimizar";
        inject.TabIndex=0; minimize.TabIndex=1; exit.TabIndex=2;
        Controls.AddRange(new Control[]{inject,minimize,exit}); LayoutButtons();
        inject.Enabled=false;
        inject.Click+=async (s,e)=>await InjectAsync(); exit.Click+=(s,e)=>Close(); minimize.Click+=(s,e)=>WindowState=FormWindowState.Minimized;
        AcceptButton=inject; CancelButton=exit;
        timer.Interval=1500; timer.Tick+=async (s,e)=>await ProbeAsync();
        if(monitor) Shown+=async (s,e)=>{ await ProbeAsync(); timer.Start(); };
        else { state=new Snapshot("LISTO","GTA está abierto. Pulsa INJECT para cargar DASD."){Ready=true}; inject.Enabled=true; }
    }
    void LayoutButtons() {
        if(ClientSize.Width<1 || ClientSize.Height<1 || theme==null) return;
        float s=ClientSize.Width/1566f;
        inject.Bounds=Theme.Rect(1121,332,314,88,s);
        minimize.Bounds=Theme.Rect(1493,40,44,44,s); exit.Bounds=Theme.Rect(1547,40,44,44,s);
        var previous=Region;
        using(var path=Theme.Rounded(new RectangleF(0,0,ClientSize.Width,ClientSize.Height),48*s)) Region=new Region(path);
        if(previous!=null) previous.Dispose();
        Redraw();
    }
    protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); LayoutButtons(); }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x02e0 && m.LParam!=IntPtr.Zero) {
            var suggested=(DpiSetup.SuggestedBounds)Marshal.PtrToStructure(m.LParam,typeof(DpiSetup.SuggestedBounds));
            Bounds=Rectangle.FromLTRB(suggested.Left,suggested.Top,suggested.Right,suggested.Bottom);
            LayoutButtons(); m.Result=IntPtr.Zero; return;
        }
        base.WndProc(ref m);
    }
    void Redraw() { if(surface!=null) { surface.Dispose(); surface=null; } Invalidate(true); }
    void EnsureSurface() {
        if(surface!=null || theme==null || ClientSize.Width<1 || ClientSize.Height<1) return;
        surface=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(surface)) theme.PaintFrame(g,ClientSize,state,error);
    }
    async Task ProbeAsync() {
        if(busy || probing || IsDisposed) return;
        probing=true;
        try {
            var next=await Task.Run(()=>Loader.Probe());
            if(IsDisposed || busy) return;
            if(failedPid!=-1 && next.Pid==failedPid) { inject.Enabled=false; return; }
            if(!error || next.Pid!=state.Pid) { state=next; error=false; }
            inject.Enabled=state.Ready; Redraw();
        } finally { probing=false; }
    }
    internal async Task InjectAsync() {
        if(busy || !state.Ready) return;
        int pid=state.Pid; busy=true; error=false; inject.Enabled=false;
        state=new Snapshot("CARGANDO","Cargando DASD. El ejecutable se cerrará al confirmar la carga."){Pid=pid}; Redraw();
        try {
            await load(pid,message=> {
                if(!IsDisposed && IsHandleCreated) BeginInvoke((Action)(()=>{ state.Message=message; Redraw(); }));
            });
            closeConfirmed=true; state=new Snapshot("CARGADO","DASD está cargado. Cerrando el ejecutable…"){Loaded=true,Pid=pid};
            Redraw(); await Task.Delay(650); Close();
        } catch(Exception e) {
            Loader.Log(e.ToString()); failedPid=pid; error=true;
            state=new Snapshot("ERROR",Loader.Explain(e)){Pid=pid}; Redraw();
        } finally { busy=false; }
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if(busy && !closeConfirmed) { e.Cancel=true; state.Message="Espera a que termine la carga. Si GTA dejó de responder, ciérralo para terminar el intento."; Redraw(); }
        base.OnFormClosing(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Left) { Native.ReleaseCapture(); Native.SendMessage(Handle,0xa1,new IntPtr(2),IntPtr.Zero); }
    }
    protected override void OnPaintBackground(PaintEventArgs e) {
        EnsureSurface(); if(surface!=null) e.Graphics.DrawImageUnscaled(surface,0,0); else e.Graphics.Clear(Color.Black);
    }
    internal void PaintButtonBackground(Graphics g,Rectangle bounds) {
        EnsureSurface(); if(surface!=null) g.DrawImage(surface,new Rectangle(Point.Empty,bounds.Size),bounds,GraphicsUnit.Pixel);
    }
    internal void SetPreviewState(Snapshot preview,bool isError) { state=preview; error=isError; inject.Enabled=state.Ready; Redraw(); }
    public void SavePreview(string path) {
        EnsureSurface();
        using(var bitmap=new Bitmap(surface)) {
            using(var g=Graphics.FromImage(bitmap)) foreach(PanelButton button in Controls)
                Theme.PaintButton(g,button.Bounds,button.Symbol,button.Enabled,false,false,false);
            bitmap.Save(path,ImageFormat.Png);
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing) { timer.Stop(); timer.Dispose(); if(surface!=null) surface.Dispose(); if(theme!=null) theme.Dispose(); }
        base.Dispose(disposing);
    }
}
}

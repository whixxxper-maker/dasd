using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.ComponentModel;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dasd {
internal sealed class Snapshot {
    public int Pid;
    public string Status, Message;
    public bool Ready, Loaded;
    public Snapshot(string status, string message) { Status=status; Message=message; }
}
internal sealed class ModuleInfo {
    public string Name, Path;
    public long Base;
    public int Size;
}
internal static class Loader {
    public const string DllHash="e887af74c125bd8a057815d8b9eb62dea76d8ef998c389840f33fa1f3750945c";
    public static string DllPath { get { return System.IO.Path.Combine(Payload.DirectoryPath,"DASD.dll"); } }
    static string PendingPath { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DASD Injector","pending.txt"); } }
    static string Identity(Process p) { return p.Id+":"+p.StartTime.ToUniversalTime().Ticks; }
    static void MarkPending(Process p) {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PendingPath));
        File.WriteAllText(PendingPath,Identity(p));
    }
    static bool IsPending(Process p) { return File.Exists(PendingPath) && File.ReadAllText(PendingPath)==Identity(p); }
    static void ClearPending() { try { if(File.Exists(PendingPath)) File.Delete(PendingPath); } catch { } }
    public static string Hash(Stream stream) {
        stream.Position=0;
        using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    public static string HashFile(string path) { using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)) return Hash(f); }
    public static bool SamePath(string a,string b) { return String.Equals(System.IO.Path.GetFullPath(a),System.IO.Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase); }
    public static void ValidateImage(Stream stream, bool dll) {
        stream.Position=0;
        using(var r=new BinaryReader(stream,Encoding.UTF8,true)) {
            if(stream.Length<256 || r.ReadUInt16()!=0x5a4d) throw new InvalidDataException("El archivo no es un programa de Windows válido.");
            stream.Position=60; uint pe=r.ReadUInt32();
            if(pe>stream.Length-128) throw new InvalidDataException("La cabecera del archivo está dañada.");
            stream.Position=pe;
            if(r.ReadUInt32()!=0x4550 || r.ReadUInt16()!=0x14c) throw new InvalidDataException("Se necesita la versión de 32 bits.");
            stream.Position=pe+22; bool isDll=(r.ReadUInt16()&0x2000)!=0;
            if(isDll!=dll || r.ReadUInt16()!=0x10b) throw new InvalidDataException("El formato del archivo no es compatible.");
        }
    }
    public static List<ModuleInfo> Modules(Process process) {
        process.Refresh(); var result=new List<ModuleInfo>();
        foreach(ProcessModule m in process.Modules) {
            using(m) result.Add(new ModuleInfo { Name=m.ModuleName,Path=m.FileName,Base=Address(m.BaseAddress),Size=m.ModuleMemorySize });
        }
        return result;
    }
    public static string Duplicate(List<ModuleInfo> modules) {
        foreach(var m in modules) {
            if(String.Equals(m.Name,"dasd.asi",StringComparison.OrdinalIgnoreCase)) return "ASI";
            if(String.Equals(m.Name,"DASD.dll",StringComparison.OrdinalIgnoreCase)) return "DLL";
            // A renamed copy of the supplied mod must not be loaded a second time.
            if(System.IO.Path.GetExtension(m.Name).Equals(".asi",StringComparison.OrdinalIgnoreCase)) {
                if(HashFile(m.Path)==DllHash) return "ASI";
            }
        }
        return null;
    }
    public static Snapshot Probe() {
        Process[] candidates=Process.GetProcessesByName("gta_sa");
        try {
            if(candidates.Length==0) return new Snapshot("GTA CERRADO","Abre GTA San Andreas y espera a que termine de cargar.");
            if(candidates.Length!=1) return new Snapshot("VARIOS GTA","Deja abierta una sola instancia de GTA San Andreas.");
            Process p=candidates[0];
            var modules=Modules(p); string duplicate=Duplicate(modules);
            if(duplicate=="ASI") return new Snapshot("ASI ACTIVO","La versión .asi ya está cargada. Cierra GTA y utiliza la instalación preparada para DLL.");
            if(duplicate=="DLL") return new Snapshot("YA CARGADO","DASD.dll ya está cargado. No hace falta volver a inyectar.") { Pid=p.Id,Loaded=true };
            if(IsPending(p)) return new Snapshot("REINICIA GTA","Una carga anterior quedó sin confirmar. Cierra y abre GTA antes de volver a intentarlo."){Pid=p.Id};
            if(!File.Exists(DllPath)) return new Snapshot("FALTA RECURSO","Vuelve a abrir el ejecutable para preparar sus archivos internos.");
            return new Snapshot("LISTO","GTA está abierto. Pulsa INJECT para cargar DASD.") { Pid=p.Id,Ready=true };
        } catch(Exception e) { return new Snapshot("NO DISPONIBLE",Explain(e)); }
        finally { foreach(var p in candidates) p.Dispose(); }
    }
    public static string Explain(Exception e) {
        var win=e as Win32Exception;
        if(win!=null && win.NativeErrorCode==5) return "No se puede acceder a GTA. Abre ambos programas con el mismo nivel de permisos.";
        if(e is FileNotFoundException) return "No se encuentra DASD.dll o uno de los archivos del juego.";
        return e.Message;
    }
    public static long Address(IntPtr p) { return unchecked((uint)p.ToInt32()); }
    public static IntPtr Pointer(long p) { if(p<0 || p>uint.MaxValue) throw new InvalidOperationException("Dirección incompatible con 32 bits."); return new IntPtr(unchecked((int)p)); }
    public static long Relocate(long localAddress, ModuleInfo local, ModuleInfo remote) {
        long offset=localAddress-local.Base;
        if(!local.Name.Equals(remote.Name,StringComparison.OrdinalIgnoreCase) || offset<0 || offset>=local.Size || offset>=remote.Size)
            throw new InvalidOperationException("No se pudo resolver la función de carga de Windows.");
        return remote.Base+offset;
    }
    static IntPtr RemoteLoader(List<ModuleInfo> remote) {
        IntPtr address=Native.GetProcAddress(Native.GetModuleHandle("kernel32.dll"),"LoadLibraryW");
        if(address==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        long value=Address(address);
        using(var self=Process.GetCurrentProcess()) {
            // LoadLibraryW may be forwarded to KernelBase; resolve its actual owning module.
            var owner=Modules(self).FirstOrDefault(m=>value>=m.Base && value<m.Base+m.Size);
            if(owner==null) throw new InvalidOperationException("No se encontró la función de carga de Windows.");
            var target=remote.FirstOrDefault(m=>m.Name.Equals(owner.Name,StringComparison.OrdinalIgnoreCase));
            if(target==null || !SamePath(owner.Path,target.Path) || owner.Size!=target.Size)
                throw new InvalidOperationException("Los módulos de Windows del juego no coinciden con los del cargador.");
            return Pointer(Relocate(value,owner,target));
        }
    }
    static string ProcessPath(IntPtr handle) {
        var b=new StringBuilder(32768); int len=b.Capacity;
        if(!Native.QueryFullProcessImageName(handle,0,b,ref len)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return b.ToString();
    }
    public static void Inject(int requestedPid,Action<string> progress) {
        if(IntPtr.Size!=4) throw new InvalidOperationException("El cargador debe ser de 32 bits.");
        var check=Probe();
        if(!check.Ready || check.Pid!=requestedPid) throw new InvalidOperationException(check.Message);
        if(DllPath.Length>=240) throw new InvalidOperationException("Mueve la carpeta del cargador a una ruta más corta para conservar la configuración.");
        // Lock the exact DLL against replacement until Windows completes the load.
        using(var dll=File.Open(DllPath,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            ValidateImage(dll,true);
            if(Hash(dll)!=DllHash) throw new InvalidDataException("DASD.dll no coincide con la versión preparada. Restaura la DLL del paquete.");
            using(var process=Process.GetProcessById(requestedPid)) {
                IntPtr h=Native.OpenProcess(0x100000|0x400|0x8|0x10|0x20|0x2,false,requestedPid);
                if(h==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                IntPtr buffer=IntPtr.Zero, thread=IntPtr.Zero; bool threadEnded=false;
                try {
                    string path=ProcessPath(h);
                    if(!System.IO.Path.GetFileName(path).Equals("gta_sa.exe",StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Solo se permite cargar en gta_sa.exe.");
                    bool wow64;
                    if(!Native.IsWow64Process(h,out wow64)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    if(Environment.Is64BitOperatingSystem && !wow64) throw new InvalidOperationException("GTA debe ser de 32 bits.");
                    var modules=Modules(process);
                    if(Duplicate(modules)!=null) throw new InvalidOperationException("DASD ya está cargado. Reinicia GTA antes de volver a intentarlo.");
                    IntPtr load=RemoteLoader(modules);
                    // Check the still-open handle rather than trusting a PID obtained earlier.
                    if(Native.WaitForSingleObject(h,0)!=0x102 || !SamePath(path,ProcessPath(h))) throw new InvalidOperationException("GTA se cerró durante la comprobación.");
                    byte[] name=Encoding.Unicode.GetBytes(DllPath+"\0");
                    buffer=Native.VirtualAllocEx(h,IntPtr.Zero,(UIntPtr)name.Length,0x3000,4);
                    if(buffer==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                    UIntPtr written;
                    if(!Native.WriteProcessMemory(h,buffer,name,(UIntPtr)name.Length,out written) || written.ToUInt64()!=(ulong)name.Length)
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    MarkPending(process);
                    uint tid; thread=Native.CreateRemoteThread(h,IntPtr.Zero,UIntPtr.Zero,load,buffer,0,out tid);
                    if(thread==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                    int seconds=0;
                    for(;;) {
                        uint wait=Native.WaitForSingleObject(thread,1000);
                        if(wait==0) { threadEnded=true; break; }
                        if(wait!=0x102) throw new Win32Exception(Marshal.GetLastWin32Error());
                        if(Native.WaitForSingleObject(h,0)==0) throw new InvalidOperationException("GTA se cerró antes de completar la carga.");
                        if(++seconds==15) progress("Windows sigue cargando la DLL. No se realizará un segundo intento mientras termine este.");
                        if(seconds==90) throw new InvalidOperationException("Windows no confirmó la carga. Cierra GTA antes de volver a intentarlo.");
                    }
                    uint result;
                    if(!Native.GetExitCodeThread(thread,out result)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    if(result==0) throw new InvalidOperationException("Windows rechazó la carga de DASD.dll. Comprueba que DirectX 9 y las dependencias del juego estén instaladas.");
                    bool confirmed=false;
                    for(int i=0;i<20;i++) {
                        if(Native.WaitForSingleObject(h,0)!=0x102) throw new InvalidOperationException("GTA se cerró durante la carga.");
                        var loaded=Modules(process).FirstOrDefault(m=>SamePath(m.Path,DllPath));
                        if(loaded!=null && loaded.Base==result) { confirmed=true; break; }
                        Thread.Sleep(100);
                    }
                    if(!confirmed) throw new InvalidOperationException("La carga terminó, pero no se pudo confirmar DASD.dll dentro de GTA. Reinicia el juego antes de reintentar.");
                    Log("DLL cargada y confirmada; PID="+requestedPid);
                } finally {
                    // Never release a pathname that a still-running Windows loader might use.
                    if(buffer!=IntPtr.Zero && (thread==IntPtr.Zero || threadEnded)) Native.VirtualFreeEx(h,buffer,UIntPtr.Zero,0x8000);
                    if(thread==IntPtr.Zero || threadEnded) ClearPending();
                    if(thread!=IntPtr.Zero) Native.CloseHandle(thread);
                    Native.CloseHandle(h);
                }
            }
        }
    }
    public static void Log(string message) {
        try {
            string dir=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DASD Injector");
            Directory.CreateDirectory(dir);
            File.AppendAllText(System.IO.Path.Combine(dir,"injector.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine);
        } catch { /* Logging cannot change the result of a load. */ }
    }
}
internal static class Native {
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder path,ref int size);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool IsWow64Process(IntPtr process,out bool wow64);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true,SetLastError=true)] internal static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr VirtualAllocEx(IntPtr process,IntPtr address,UIntPtr size,uint type,uint protection);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool VirtualFreeEx(IntPtr process,IntPtr address,UIntPtr size,uint type);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool WriteProcessMemory(IntPtr process,IntPtr address,byte[] bytes,UIntPtr size,out UIntPtr written);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern IntPtr CreateRemoteThread(IntPtr process,IntPtr attributes,UIntPtr stack,IntPtr start,IntPtr param,uint flags,out uint id);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool GetExitCodeThread(IntPtr thread,out uint code);
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam);
}
}

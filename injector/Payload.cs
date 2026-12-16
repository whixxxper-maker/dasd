using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Diagnostics;

namespace Dasd {
internal static class Payload {
    const string PreviousHash="936831a4cfb296b5a458e058c9716f4f86857af8cee6376b9d257923e2f6177a";
    const string CurrentPredecessor="84095ec5abc5b042e142aeb86724dad72b083b9c611bac62f6169ccc5bfe4bf2";
    const string LatestPredecessor="6de6232aad75aa6977455169df4cc72e7db067f5825a02d1d61b13724e527349";
    const string OlderHash="bc4519c22b6779c1c9857c5cefec1d95f9ddad5d9d43e5a5516f7ccdbac62d1e";
    const string NitroPredecessor="e628e31a0ce425a1beecd46107bcf73f0b2b281d0eb5a84653de644907606b1a";
    const string SmoothPredecessor="00aa8baaae3613c2621b5b7d8db4ef8b3cc2393ba4f8bb65443e182cde2bf029";
    const string ContextPredecessor="ac95a44914496c9ad34b100a82f63c6206e6f4c12059c6d1b634da823c0c74f4";
    const string LimbsPredecessor="9a27bb0d4cce3b555c55b73a4c3d479d628ece8590d6c86e3f1bade6513e4cdd";
    const string FindPredecessor="93878268147bff6c7b558fc462a07efec096e0528fc47e62762711fc80e4d8b3";
    static bool KnownPrevious(string hash) {
        return hash == FindPredecessor || hash == LimbsPredecessor || hash == ContextPredecessor || hash == SmoothPredecessor || hash == NitroPredecessor || hash == LatestPredecessor || hash == CurrentPredecessor || hash == PreviousHash || hash == OlderHash;
    }
    public static string DirectoryPath {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DASD Injector","runtime"); }
    }
    public static void Prepare() {
        using(var mutex=new Mutex(false,"Local\\DASD.Payload.1")) {
            bool acquired=false;
            try {
                try { acquired=mutex.WaitOne(15000); } catch(AbandonedMutexException) { acquired=true; }
                if(!acquired) throw new IOException("Otro cargador está preparando sus archivos. Inténtalo de nuevo en unos segundos.");
                Extract(DirectoryPath);
            } finally { if(acquired) mutex.ReleaseMutex(); }
        }
    }
    // Standard, visible on-disk resources; no obfuscation, memory mapping or trace removal.
    static bool GameRunning() {
        var games=Process.GetProcessesByName("gta_sa");
        try { return games.Length!=0; }
        finally { foreach(var game in games) game.Dispose(); }
    }
    internal static void Extract(string directory) { Extract(directory,GameRunning); }
    internal static void Extract(string directory,Func<bool> gameRunning) {
        Directory.CreateDirectory(directory);
        string target=Path.Combine(directory,"DASD.dll");
        bool exists=File.Exists(target);
        string present=exists?Loader.HashFile(target):null;
        bool upgrade=exists && present!=Loader.DllHash;
        if(upgrade) {
            if(!KnownPrevious(present))
                throw new InvalidDataException("El módulo guardado en "+directory+" no coincide con esta versión. Conserva una copia y retíralo antes de volver a abrir el cargador.");
            if(gameRunning())
                throw new IOException("Cierra GTA/SA-MP y vuelve a abrir este ejecutable para actualizar DASD. Tu configuración se conservará.");
        }
        if(!exists || upgrade) {
            string staging=target+".new";
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("DASD.dll")) {
                if(source==null) throw new InvalidDataException("El ejecutable no contiene el módulo DASD.");
                Loader.ValidateImage(source,true);
                if(Loader.Hash(source)!=Loader.DllHash) throw new InvalidDataException("El recurso DASD está dañado.");
                source.Position=0;
                using(var output=new FileStream(staging,FileMode.Create,FileAccess.Write,FileShare.None)) {
                    source.CopyTo(output); output.Flush(true);
                }
            }
            if(Loader.HashFile(staging)!=Loader.DllHash) throw new InvalidDataException("No se pudo verificar el módulo extraído.");
            if(upgrade) {
                // Only the exact known predecessor is replaced; retain a recoverable backup.
                if(Loader.HashFile(target)!=present || gameRunning())
                    throw new IOException("El juego o el módulo cambió durante la actualización. Cierra GTA/SA-MP y vuelve a intentarlo.");
                string backup=target+".previous-"+Guid.NewGuid().ToString("N")+".bak";
                File.Replace(staging,target,backup);
            } else File.Move(staging,target);
            if(Loader.HashFile(target)!=Loader.DllHash) throw new InvalidDataException("No se pudo verificar la actualización de DASD.");
        }
        string config=Path.Combine(directory,"dasd.actor.cfg");
        if(!File.Exists(config)) {
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("default.actor.cfg"))
            using(var output=new FileStream(config,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                if(source==null) throw new InvalidDataException("Falta la configuración inicial del ejecutable.");
                source.CopyTo(output); output.Flush(true);
            }
        }
    }
}
}

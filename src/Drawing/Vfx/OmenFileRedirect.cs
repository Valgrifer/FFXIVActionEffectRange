using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.System.File;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace ActionEffectRange.Drawing.Vfx
{
    // Makes the game load some of its file paths from local files.
    // Used for the plain omens (paths that do not exist in the game data).
    // - With Penumbra: through a temporary mod (Penumbra IPC) in the collection
    //   assigned to Base (Default).
    // - Without (or if the IPC fails): with an own hook, the way Penumbra does it:
    //   game file reads go through ReadSqPack; for a redirected path the file
    //   descriptor is switched to "unpacked" mode with the local path, and the
    //   game's own ReadFile loads it from the disk.
    internal static unsafe class OmenFileRedirect
    {
        private const string PenumbraTag = "ActionEffectRange";
        private const int PenumbraPriority = 99;
        private const byte PenumbraBaseCollection = 224;    // ApiCollectionType.Default
        // Collection the temporary mod is in
        private static Guid penumbraCollection;

        // Same signatures as Penumbra
        private const string ReadSqPackSig = "40 56 41 56 48 83 EC ?? 0F BE 02";
        private const string ReadFileSig = "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? "
            + "57 41 54 41 55 41 56 41 57 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? "
            + "48 33 C4 48 89 84 24 ?? ?? ?? ?? 48 63 42";

        // Offsets in the file descriptor (as in Penumbra)
        private const int FilePathOffset = 0x70;            // UTF-16 path
        private const int FileInterfacePathOffset = 0x21;   // UTF-16 path

        private delegate byte ReadDelegate(nint resourceManager,
            FileDescriptor* fileDescriptor, int priority, bool isSync);

        private static Hook<ReadDelegate>? readSqPackHook;
        private static ReadDelegate? readFile;
        // Game path -> local file path
        private static readonly ConcurrentDictionary<string, string> redirects = new();

        private static bool enabled;
        private static bool usePenumbra;

        public static bool IsEnabled => enabled;

        public static bool Enable()
        {
            if (enabled) return true;
            if (PenumbraEnabled())
            {
                usePenumbra = enabled = true;
                PluginLog.Information("Plain omens loaded through Penumbra");
                return true;
            }
            return enabled = EnableHook();
        }

        private static bool PenumbraEnabled()
        {
            try
            {
                return PluginInterface.GetIpcSubscriber<bool>("Penumbra.GetEnabledState")
                    .InvokeFunc();
            }
            catch
            {
                return false;   // not installed / not loaded
            }
        }

        // Sends all the redirections to Penumbra (the mod is replaced);
        //  false if Penumbra could not take them
        private static bool UpdatePenumbraMod()
        {
            try
            {
                if (penumbraCollection == Guid.Empty)
                {
                    var collection = PluginInterface
                        .GetIpcSubscriber<byte, (Guid Id, string Name)?>("Penumbra.GetCollection")
                        .InvokeFunc(PenumbraBaseCollection);
                    if (collection == null)
                    {
                        PluginLog.Error("Penumbra has no collection assigned to Base");
                        return false;
                    }
                    penumbraCollection = collection.Value.Id;
                    PluginLog.Information(
                        $"Plain omens added to the Penumbra collection {collection.Value.Name}");
                }
                var ec = PluginInterface
                    .GetIpcSubscriber<string, Guid, Dictionary<string, string>, string, int, int>(
                        "Penumbra.AddTemporaryMod.V5")
                    .InvokeFunc(PenumbraTag, penumbraCollection,
                        new Dictionary<string, string>(redirects),
                        string.Empty, PenumbraPriority);
                // 0: success, 1: nothing changed
                if (ec is 0 or 1) return true;
                PluginLog.Error($"Penumbra refused the plain omens (error {ec})");
            }
            catch (Exception e)
            {
                PluginLog.Error($"Could not send the plain omens to Penumbra: {e}");
            }
            return false;
        }

        private static void RemovePenumbraMod()
        {
            if (penumbraCollection == Guid.Empty) return;
            try
            {
                PluginInterface.GetIpcSubscriber<string, Guid, int, int>(
                        "Penumbra.RemoveTemporaryMod.V5")
                    .InvokeFunc(PenumbraTag, penumbraCollection, PenumbraPriority);
                penumbraCollection = Guid.Empty;
            }
            catch (Exception e)
            {
                PluginLog.Warning($"Could not remove the plain omens from Penumbra: {e}");
            }
        }

        private static bool EnableHook()
        {
            if (readSqPackHook != null) return true;
            try
            {
                readFile = Marshal.GetDelegateForFunctionPointer<ReadDelegate>(
                    SigScanner.ScanText(ReadFileSig));
                readSqPackHook = InteropProvider.HookFromSignature<ReadDelegate>(
                    ReadSqPackSig, ReadSqPackDetour);
                readSqPackHook.Enable();
                PluginLog.Information("Plain omens loaded through the own file hook");
                return true;
            }
            catch (Exception e)
            {
                PluginLog.Error($"Could not hook the game file loading, " +
                    $"the game's own omens are used: {e}");
                readSqPackHook?.Dispose();
                readSqPackHook = null;
                readFile = null;
                return false;
            }
        }

        public static void Disable()
        {
            if (usePenumbra && !redirects.IsEmpty) RemovePenumbraMod();
            enabled = usePenumbra = false;
            readSqPackHook?.Dispose();
            readSqPackHook = null;
            readFile = null;
            redirects.Clear();
            PlainOmens.Reset();
        }

        // False if the file cannot be redirected (the game's own omen is used then)
        public static bool Add(string gamePath, string localPath)
        {
            if (!enabled) return false;
            redirects[gamePath] = localPath;
            if (!usePenumbra || UpdatePenumbraMod()) return true;
            // Penumbra failed: own hook instead
            RemovePenumbraMod();
            usePenumbra = false;
            if (EnableHook()) return true;
            enabled = false;
            redirects.TryRemove(gamePath, out _);
            return false;
        }

        private static byte ReadSqPackDetour(nint resourceManager,
            FileDescriptor* fileDescriptor, int priority, bool isSync)
        {
            try
            {
                if (!redirects.IsEmpty && fileDescriptor != null
                    && fileDescriptor->ResourceHandle != null
                    && redirects.TryGetValue(
                        fileDescriptor->ResourceHandle->FileName.ToString(), out var localPath))
                    return ReadLocal(resourceManager, fileDescriptor, priority, isSync, localPath);
            }
            catch (Exception e)
            {
                PluginLog.Error($"Error while redirecting a game file: {e}");
            }
            return readSqPackHook!.Original(resourceManager, fileDescriptor, priority, isSync);
        }

        private static byte ReadLocal(nint resourceManager, FileDescriptor* fileDescriptor,
            int priority, bool isSync, string localPath)
        {
            fileDescriptor->FileMode = FileMode.LoadUnpackedResource;

            // Temporary file interface holding the path; it starts on an odd address
            //  so that its path (at +0x21) is aligned
            var buffer = stackalloc char[0x11 + localPath.Length + 1 + 8];
            var fileInterface = (byte*)buffer + 1;
            *(nint*)((byte*)fileDescriptor + 0x30) = (nint)fileInterface;
            WritePath((char*)(fileInterface + FileInterfacePathOffset), localPath);
            WritePath((char*)((byte*)fileDescriptor + FilePathOffset), localPath);

            return readFile!(resourceManager, fileDescriptor, priority, isSync);
        }

        private static void WritePath(char* dest, string path)
        {
            for (var i = 0; i < path.Length; i++) dest[i] = path[i];
            dest[path.Length] = '\0';
        }
    }
}

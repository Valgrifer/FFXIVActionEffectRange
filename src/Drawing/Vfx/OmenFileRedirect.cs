using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.System.File;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace ActionEffectRange.Drawing.Vfx
{
    // Makes the game load some of its file paths from local files, the way
    // Penumbra does: game file reads go through ReadSqPack; for a redirected path
    // the file descriptor is switched to "unpacked" mode with the local path, and
    // the game's own ReadFile loads it from the disk.
    // Used for the plain omens (paths that do not exist in the game data).
    internal static unsafe class OmenFileRedirect
    {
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

        public static bool IsEnabled => readSqPackHook != null;

        public static bool Enable()
        {
            if (readSqPackHook != null) return true;
            try
            {
                readFile = Marshal.GetDelegateForFunctionPointer<ReadDelegate>(
                    SigScanner.ScanText(ReadFileSig));
                readSqPackHook = InteropProvider.HookFromSignature<ReadDelegate>(
                    ReadSqPackSig, ReadSqPackDetour);
                readSqPackHook.Enable();
                return true;
            }
            catch (Exception e)
            {
                PluginLog.Error($"Could not hook the game file loading, " +
                    $"the game's own omens are used: {e}");
                Disable();
                return false;
            }
        }

        public static void Disable()
        {
            readSqPackHook?.Dispose();
            readSqPackHook = null;
            readFile = null;
            redirects.Clear();
            PlainOmens.Reset();
        }

        public static void Add(string gamePath, string localPath)
            => redirects[gamePath] = localPath;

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

using System;
using System.IO;
using System.Runtime.InteropServices;

public static class LibraryPad {
    [StructLayout(LayoutKind.Sequential)]
    public struct State {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short X, Y, RightX, RightY;
    }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out State state);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
    const string Sdl = "SDL3.dll";
    const uint Gamepad = 0x2000;
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_SetHint(string name, string value);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_Init(uint flags);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern void SDL_QuitSubSystem(uint flags);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)]
    static extern void SDL_SetGamepadEventsEnabled([MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern void SDL_UpdateGamepads();
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr SDL_GetGamepads(out int count);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern void SDL_free(IntPtr memory);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr SDL_OpenGamepad(uint id);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern void SDL_CloseGamepad(IntPtr gamepad);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GamepadConnected(IntPtr gamepad);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr SDL_GetGamepadName(IntPtr gamepad);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SDL_GetGamepadButton(IntPtr gamepad, int button);
    [DllImport(Sdl, CallingConvention=CallingConvention.Cdecl)] static extern short SDL_GetGamepadAxis(IntPtr gamepad, int axis);

    static readonly int[] ButtonIds = { 13, 14, 6, 9, 10, 0, 1, 2, 5, 11, 12 };
    static readonly ushort[] Masks = { 4, 8, 16, 256, 512, 4096, 8192, 16384, 1024, 1, 2 };
    static IntPtr pad;
    static bool initialized;
    static long nextScan;
    public static string Name { get; private set; }
    public static bool PlayStation { get { return Name != null && Name.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0; } }

    public static void Initialize(string steamPath) { Initialize(steamPath, false); }

    public static void Initialize(string steamPath, bool background) {
        if (String.IsNullOrEmpty(steamPath)) return;
        var path = Path.GetFullPath(Path.Combine(steamPath, Sdl));
        if (!File.Exists(path) || LoadLibrary(path) == IntPtr.Zero) return;
        try {
            if (background) SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
            initialized = SDL_Init(Gamepad);
            if (initialized) SDL_SetGamepadEventsEnabled(false);
        } catch (EntryPointNotFoundException) { initialized = false; }
    }

    static void FindPad() {
        int count;
        IntPtr ids = SDL_GetGamepads(out count);
        if (ids == IntPtr.Zero) return;
        try {
            for (int i = 0; i < count; i++) {
                var candidate = SDL_OpenGamepad(unchecked((uint)Marshal.ReadInt32(ids, i * 4)));
                if (candidate == IntPtr.Zero) continue;
                string name = Marshal.PtrToStringAnsi(SDL_GetGamepadName(candidate)) ?? "Controller";
                bool dualSense = name.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0;
                if (pad == IntPtr.Zero || dualSense) {
                    if (pad != IntPtr.Zero) SDL_CloseGamepad(pad);
                    pad = candidate;
                    Name = name;
                    if (dualSense) break;
                } else {
                    SDL_CloseGamepad(candidate);
                }
            }
        } finally { SDL_free(ids); }
    }

    public static bool Poll(out State state) {
        state = new State();
        if (initialized) {
            SDL_UpdateGamepads();
            if (pad != IntPtr.Zero && !SDL_GamepadConnected(pad)) {
                SDL_CloseGamepad(pad);
                pad = IntPtr.Zero;
            }
            if ((pad == IntPtr.Zero || !PlayStation) && DateTime.UtcNow.Ticks >= nextScan) {
                nextScan = DateTime.UtcNow.AddMilliseconds(500).Ticks;
                FindPad();
            }
            if (pad != IntPtr.Zero) {
                state.X = SDL_GetGamepadAxis(pad, 0);
                state.Y = SDL_GetGamepadAxis(pad, 1);
                for (int i = 0; i < ButtonIds.Length; i++) {
                    if (SDL_GetGamepadButton(pad, ButtonIds[i])) state.Buttons |= Masks[i];
                }
                return true;
            }
        }
        for (uint port = 0; port < 4; port++) {
            if (XInputGetState(port, out state) == 0) {
                Name = "XInput controller";
                state.Y = (short)(state.Y == Int16.MinValue ? Int16.MaxValue : -state.Y);
                return true;
            }
        }
        Name = null;
        return false;
    }

    public static void Shutdown() {
        if (!initialized) return;
        if (pad != IntPtr.Zero) SDL_CloseGamepad(pad);
        SDL_QuitSubSystem(Gamepad);
    }
}

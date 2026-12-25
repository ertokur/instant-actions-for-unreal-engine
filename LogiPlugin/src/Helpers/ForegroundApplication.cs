namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Runtime.InteropServices;

    // Process id of the application in front, 0 when unknown.
    internal static class ForegroundApplication
    {
        private static Boolean _macFailed;

        public static Int32 GetProcessId()
        {
            if (OperatingSystem.IsWindows())
            {
                var hwnd = Windows.GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                {
                    return 0;
                }

                Windows.GetWindowThreadProcessId(hwnd, out var pid);
                return (Int32)pid;
            }

            return OperatingSystem.IsMacOS() && !_macFailed ? GetMacProcessId() : 0;
        }

        // [[[NSWorkspace sharedWorkspace] frontmostApplication] processIdentifier]
        private static Int32 GetMacProcessId()
        {
            try
            {
                var pool = Mac.PushPool();
                try
                {
                    var workspace = Mac.Send(Mac.GetClass("NSWorkspace"), Mac.GetSelector("sharedWorkspace"));
                    var application = Mac.Send(workspace, Mac.GetSelector("frontmostApplication"));
                    return application == IntPtr.Zero ? 0 : Mac.SendInt32(application, Mac.GetSelector("processIdentifier"));
                }
                finally
                {
                    Mac.PopPool(pool);
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                _macFailed = true;
                PluginLog.Warning(ex, "Cannot find out which application is in front");
                return 0;
            }
        }

        private static class Windows
        {
            [DllImport("user32.dll")]
            public static extern IntPtr GetForegroundWindow();

            [DllImport("user32.dll")]
            public static extern UInt32 GetWindowThreadProcessId(IntPtr hWnd, out UInt32 processId);
        }

        private static class Mac
        {
            private const String ObjC = "/usr/lib/libobjc.A.dylib";

            [DllImport(ObjC, EntryPoint = "objc_getClass")]
            public static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] String name);

            [DllImport(ObjC, EntryPoint = "sel_registerName")]
            public static extern IntPtr GetSelector([MarshalAs(UnmanagedType.LPUTF8Str)] String name);

            [DllImport(ObjC, EntryPoint = "objc_msgSend")]
            public static extern IntPtr Send(IntPtr receiver, IntPtr selector);

            [DllImport(ObjC, EntryPoint = "objc_msgSend")]
            public static extern Int32 SendInt32(IntPtr receiver, IntPtr selector);

            [DllImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
            public static extern IntPtr PushPool();

            [DllImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
            public static extern void PopPool(IntPtr pool);
        }
    }
}

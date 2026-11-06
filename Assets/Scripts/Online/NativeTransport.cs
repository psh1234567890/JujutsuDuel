using System;
using System.Runtime.InteropServices;
namespace JujutsuDuel.Online
{
internal static class NativeTransport
{
    const string Library = "JujutsuNet";
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int JD_Init();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    internal static extern uint JD_Connect(string address, int port);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void JD_Poll();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int JD_NextEvent(out uint connection, out int state);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int JD_Receive(out uint connection, [Out] byte[] data, int capacity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int JD_Send(uint connection, byte[] data, int length, int reliable);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void JD_Close(uint connection);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void JD_Shutdown();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int JD_Version();
    internal static bool Send(uint connection, byte[] data,
                              bool reliable = false) => JD_Send(connection, data, data.Length, reliable? 1: 0) != 0;
}
}

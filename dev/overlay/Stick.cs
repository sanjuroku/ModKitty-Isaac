// The right stick of the first controller (XInput), from -1 to 1. Read without the focus, and only read.
using System;
using System.IO;
using System.Runtime.InteropServices;

static class Stick
{
    [StructLayout(LayoutKind.Sequential)] struct State { public uint Packet; public ushort Buttons; public byte L, R; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4")] static extern uint XInputGetState(uint user, out State s);
    public static string File;   // for tests: a file with the two numbers
    static DateTime next; static uint user = 4;

    public static bool Read(out float x, out float y)
    {
        x = y = 0; State s;
        if (File != null)
        {
            string[] p; try { p = System.IO.File.ReadAllText(File).Split(' '); } catch (IOException) { return false; }
            return p.Length == 2 && float.TryParse(p[0], out x) && float.TryParse(p[1], out y);
        }
        if (user < 4 && XInputGetState(user, out s) == 0) { x = s.RX / 32768f; y = s.RY / 32768f; return true; }
        user = 4; if (DateTime.UtcNow < next) return false;
        next = DateTime.UtcNow.AddSeconds(3);   // asking for one that is not there takes time
        for (uint i = 0; i < 4 && user == 4; i++) if (XInputGetState(i, out s) == 0) user = i;
        return false;
    }
}

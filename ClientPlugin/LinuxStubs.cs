#if LINUX
// Native Linux (Pulsar's Interim.bin) has no WinForms, GDI+ or user32: the second screen and the map's own window are
// Windows only. These stand in for them there, so the rest of the map compiles and runs unchanged.
using VRageMath;

namespace SDX2_SystemMap;

/// <summary>As in MapWindow.cs (input from the second screen's window, which Linux never has).</summary>
internal struct WinInput
{
    public enum K : byte { TouchDown, TouchMove, TouchUp, TouchLost, MouseMove, MouseDown, MouseUp, Wheel }
    public K Kind;
    public int Id;
    public float X, Y;
    public int Delta;
}

internal static class SecondScreen
{
    public sealed class NoHub { public void Load() { } public void Tick() { } public void Unload() { } }
    public static readonly NoHub Hub = new NoHub();
    public static bool IsOpen => false;
    public static bool Available => false;
    public static bool Inactive => false;
    public static void Update(double now) { }
    public static void Reset() { }
    public static void Set(bool on) { }
    public static void Toggle() { }
    public static void Echo(string text, bool ok) { }
}
/// <summary>The 2nd Screen tab on Linux: a note that it is Windows only.</summary>
internal sealed partial class SettingsScreen
{
    private Vector4? secondPreview;
    private void DrawSecond(Vector4 pv) { }
    private void SecondPage(MapSettings s, float top, float leftL, float leftC, float rightL, float rightC)
    {
        Column(leftL, leftC, top);
        Section("SECOND SCREEN");
        Label("The second screen needs Windows: it isn't available on Linux.", null);
    }
}
#endif

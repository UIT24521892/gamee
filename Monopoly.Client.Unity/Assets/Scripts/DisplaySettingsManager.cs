using UnityEngine;

public static class DisplaySettingsManager
{
    private const string WidthKey = "display.width";
    private const string HeightKey = "display.height";
    private const string FullscreenKey = "display.fullscreen";

    public struct DisplayPreset
    {
        public readonly int Width;
        public readonly int Height;

        public DisplayPreset(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public string Label => $"{Width}x{Height}";
    }

    public static readonly DisplayPreset[] Presets =
    {
        new DisplayPreset(1280, 720),
        new DisplayPreset(1600, 900),
        new DisplayPreset(1920, 1080)
    };

    public static bool IsFullscreen =>
        PlayerPrefs.HasKey(FullscreenKey)
            ? PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) != 0
            : Screen.fullScreen;

    public static int CurrentWidth => PlayerPrefs.GetInt(WidthKey, Screen.width);
    public static int CurrentHeight => PlayerPrefs.GetInt(HeightKey, Screen.height);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplySavedBeforeSceneLoad()
    {
        if (!PlayerPrefs.HasKey(WidthKey) || !PlayerPrefs.HasKey(HeightKey))
            return;

        ApplyResolution(
            PlayerPrefs.GetInt(WidthKey, Screen.width),
            PlayerPrefs.GetInt(HeightKey, Screen.height),
            IsFullscreen,
            save: false);
    }

    public static void ApplyPreset(int presetIndex, bool fullscreen)
    {
        presetIndex = Mathf.Clamp(presetIndex, 0, Presets.Length - 1);
        DisplayPreset preset = Presets[presetIndex];
        ApplyResolution(preset.Width, preset.Height, fullscreen, save: true);
    }

    public static void SetFullscreen(bool fullscreen)
    {
        int width = Mathf.Max(640, CurrentWidth);
        int height = Mathf.Max(360, CurrentHeight);
        ApplyResolution(width, height, fullscreen, save: true);
    }

    private static void ApplyResolution(int width, int height, bool fullscreen, bool save)
    {
        width = Mathf.Clamp(width, 640, 7680);
        height = Mathf.Clamp(height, 360, 4320);
        FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;

        Screen.SetResolution(width, height, mode);

        if (!save)
            return;

        PlayerPrefs.SetInt(WidthKey, width);
        PlayerPrefs.SetInt(HeightKey, height);
        PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
        PlayerPrefs.Save();
    }
}

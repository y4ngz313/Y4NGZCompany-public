using System.Collections.Generic;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 F1: the stock settings page as obstacle data. Source: LC v81
    /// <c>Systems/UI/Canvas/QuickMenu/SettingsPanel</c> in level3 (SampleSceneRelay), identical in
    /// level2 (MainMenu) <c>Canvas/MenuContainer/SettingsPanel</c>; offline UnityPy read of every
    /// active GameObject with a CanvasRenderer (graphics enabled or not, hover highlights included),
    /// as SettingsPanel-local boxes (xMin, yMin, xMax, yMax). The inactive KeybindsPanel and
    /// PleaseConfirmChangesPanel are not part of the page.
    /// </summary>
    internal static class StockSettingsPanelBoxes
    {
        internal static readonly (string Path, LayoutBox Box)[] All =
        {
            Box("Headers/ChangesNotApplied", -411.8f, -153.6f, -288.2f, -136.4f),
            Box("Headers/Display", 158.4f, 226.6f, 282.0f, 243.7f),
            Box("Headers/BoxFrame (1)", 151.6f, 14.7f, 359.4f, 251.3f),
            Box("Headers/BoxFrame (2)", -484.0f, -106.8f, -277.6f, 73.3f),
            Box("Headers/Graphics", -53.2f, 226.6f, 65.2f, 243.7f),
            Box("Headers/BoxFrame (3)", -59.5f, 14.7f, 139.5f, 251.3f),
            Box("Headers/Accessibility", 158.5f, -18.2f, 296.0f, -2.0f),
            Box("MicSettings/BoxFrame", -480.3f, 139.2f, -69.7f, 251.3f),
            Box("MicSettings/VolumeDisplay/VolumeMeterBG", -371.2f, 114.4f, -261.3f, 216.0f),
            Box("MicSettings/VolumeDisplay/VolumeMeter", -371.2f, 114.4f, -261.3f, 216.0f),
            Box("MicSettings/ChooseDevice", -357.5f, 184.8f, -111.1f, 234.4f),
            Box("MicSettings/ChooseDevice/Text (TMP)", -352.5f, 188.5f, -116.3f, 229.2f),
            Box("MicSettings/SpeakerButton", -452.1f, 167.1f, -382.1f, 233.3f),
            Box("MicSettings/SpeakerButton/EnabledText", -475.2f, 150.4f, -359.0f, 168.0f),
            Box("MicSettings/TalkMode", -252.9f, 148.5f, -107.1f, 175.5f),
            Box("MicSettings/TalkMode/Image (1)", -311.3f, 148.2f, -164.7f, 175.8f),
            Box("MicSettings/TalkMode/Text", -245.7f, 152.0f, -111.7f, 172.0f),
            Box("BrightnessSetting/Image", 230.3f, 38.3f, 252.1f, 46.1f),
            Box("BrightnessSetting/Slider/Background", 161.1f, 37.2f, 321.1f, 47.2f),
            Box("BrightnessSetting/Slider/Fill Area/Fill", 161.1f, 37.2f, 239.1f, 37.2f),
            Box("BrightnessSetting/Slider/Handle Slide Area/Handle", 231.1f, 32.2f, 251.1f, 52.2f),
            Box("BrightnessSetting/Text (1)", 165.5f, 53.5f, 289.1f, 70.6f),
            Box("BackButton", -454.0f, -177.6f, -172.0f, -147.6f),
            Box("BackButton/SelectionHighlight", -454.4f, -173.1f, -142.3f, -152.0f),
            Box("BackButton/Text (TMP)", -454.0f, -177.6f, -172.0f, -147.6f),
            Box("Confirm", -454.0f, -141.7f, -172.0f, -111.7f),
            Box("Confirm/SelectionHighlight", -454.4f, -137.2f, -142.3f, -116.1f),
            Box("Confirm/Text (TMP)", -454.0f, -141.7f, -172.0f, -111.7f),
            Box("KeybindingsButton", -479.0f, -80.7f, -269.4f, -50.7f),
            Box("KeybindingsButton/SelectionHighlight", -479.4f, -76.2f, -167.3f, -55.1f),
            Box("KeybindingsButton/Text (TMP)", -479.0f, -80.7f, -269.4f, -50.7f),
            Box("SetToDefault", 76.0f, -177.0f, 358.0f, -147.0f),
            Box("SetToDefault/SelectionHighlight", 75.6f, -172.5f, 387.7f, -151.4f),
            Box("SetToDefault/Text (TMP)", 76.0f, -177.0f, 358.0f, -147.0f),
            Box("ControlsOptions/Controls", -474.6f, 46.8f, -351.0f, 64.0f),
            Box("ControlsOptions/LookSensitivity/Image", -409.3f, 4.1f, -387.5f, 11.9f),
            Box("ControlsOptions/LookSensitivity/Slider/Background", -475.0f, 3.0f, -315.0f, 13.0f),
            Box("ControlsOptions/LookSensitivity/Slider/Fill Area/Fill", -475.0f, 3.0f, -400.7f, 3.0f),
            Box("ControlsOptions/LookSensitivity/Slider/Handle Slide Area/Handle", -408.7f, -2.0f, -388.7f, 18.0f),
            Box("ControlsOptions/LookSensitivity/Text (1)", -475.0f, 19.3f, -333.0f, 36.5f),
            Box("ControlsOptions/InvertYAxis/Background", -367.6f, -36.1f, -350.4f, -18.9f),
            Box("ControlsOptions/InvertYAxis/Background/Checkmark", -366.5f, -35.0f, -351.5f, -20.0f),
            Box("ControlsOptions/InvertYAxis/Text (2)", -476.5f, -36.4f, -334.5f, -19.2f),
            Box("ArachniphobiaMode/Background", 330.0f, -105.0f, 347.2f, -87.8f),
            Box("ArachniphobiaMode/Background/Checkmark", 331.1f, -103.9f, 346.1f, -88.9f),
            Box("ArachniphobiaMode/Text (2)", 164.3f, -105.3f, 334.9f, -88.1f),
            Box("HeadBobbing/Background", 330.0f, -79.6f, 347.2f, -62.4f),
            Box("HeadBobbing/Background/Checkmark", 331.1f, -78.5f, 346.1f, -63.5f),
            Box("HeadBobbing/Text (2)", 164.3f, -79.9f, 334.9f, -62.7f),
            Box("ToggleSprint/Background", 330.0f, -53.6f, 347.2f, -36.4f),
            Box("ToggleSprint/Background/Checkmark", 331.1f, -52.5f, 346.1f, -37.5f),
            Box("ToggleSprint/Text (2)", 164.3f, -53.9f, 334.9f, -36.7f),
            Box("MasterVolume/Image", -407.3f, 95.1f, -385.5f, 102.9f),
            Box("MasterVolume/Slider/Background", -473.0f, 94.0f, -313.0f, 104.0f),
            Box("MasterVolume/Slider/Fill Area/Fill", -473.0f, 94.0f, -325.0f, 94.0f),
            Box("MasterVolume/Slider/Handle Slide Area/Handle", -333.0f, 89.0f, -313.0f, 109.0f),
            Box("MasterVolume/Text (1)", -473.0f, 110.3f, -331.0f, 127.5f),
            Box("FramerateCap", 159.6f, 159.1f, 352.2f, 189.1f),
            Box("FramerateCap/Label", 169.6f, 165.1f, 327.2f, 182.1f),
            Box("FramerateCap/Arrow", 327.2f, 164.1f, 347.2f, 184.1f),
            Box("FramerateCap/Label2", 164.1f, 196.9f, 291.7f, 210.7f),
            Box("FullscreenMode", 159.6f, 91.2f, 352.4f, 121.2f),
            Box("FullscreenMode/Label", 169.6f, 97.2f, 327.4f, 114.2f),
            Box("FullscreenMode/Arrow", 327.4f, 96.2f, 347.4f, 116.2f),
            Box("FullscreenMode/Label2", 164.1f, 128.1f, 332.5f, 142.6f),
            Box("TerrainDetail", -53.0f, 161.0f, 131.9f, 191.0f),
            Box("TerrainDetail/Label", -43.0f, 167.0f, 106.9f, 184.0f),
            Box("TerrainDetail/Arrow", 106.9f, 166.0f, 126.9f, 186.0f),
            Box("TerrainDetail/Label2", -49.2f, 195.4f, 112.8f, 209.9f),
            Box("MotionBlur", -53.0f, 106.5f, 131.9f, 136.5f),
            Box("MotionBlur/Label", -43.0f, 112.5f, 106.9f, 129.5f),
            Box("MotionBlur/Arrow", 106.9f, 111.5f, 126.9f, 131.5f),
            Box("MotionBlur/Label2", -49.2f, 139.2f, 112.8f, 153.7f),
            Box("PixelRes", -53.0f, 52.8f, 131.9f, 82.8f),
            Box("PixelRes/Label", -43.0f, 58.8f, 106.9f, 75.8f),
            Box("PixelRes/Arrow", 106.9f, 57.8f, 126.9f, 77.8f),
            Box("PixelRes/Label2", -49.2f, 85.5f, 112.8f, 100.0f),
            Box("AdvancedLighting/Background", 88.8f, 25.6f, 106.0f, 42.8f),
            Box("AdvancedLighting/Background/Checkmark", 89.9f, 26.7f, 104.9f, 41.7f),
            Box("AdvancedLighting/Text (2)", -43.1f, 24.2f, 110.6f, 44.2f),
            Box("FramerateCounter", 54.5f, 239.5f, 129.5f, 261.3f),
        };

        /// <summary>
        /// #1523 W7: the TMP text of the box titles in <see cref="All"/> (Pilot lc_find on the LC v81 SettingsPanel,
        /// trimmed); ACCESSIBILITY has no frame.
        /// </summary>
        internal static readonly (string Path, string Text)[] Titles =
        {
            ("Headers/Graphics", "GRAPHICS"),
            ("Headers/Accessibility", "ACCESSIBILITY"),
            ("ControlsOptions/Controls", "CONTROLS"),
            ("Headers/Display", "DISPLAY"),
        };

        /// <summary>
        /// #1523 W7: the box frame Images in <see cref="All"/> (no Selectable): DISPLAY, CONTROLS, GRAPHICS and the
        /// untitled mic box.
        /// </summary>
        internal static readonly string[] Frames =
        {
            "Headers/BoxFrame (1)",
            "Headers/BoxFrame (2)",
            "Headers/BoxFrame (3)",
            "MicSettings/BoxFrame",
        };

        internal static LayoutBox Find(string path)
        {
            foreach ((string Path, LayoutBox Box) entry in All)
            {
                if (entry.Path == path)
                    return entry.Box;
            }
            throw new KeyNotFoundException(path);
        }

        private static (string, LayoutBox) Box(string path, float xMin, float yMin, float xMax, float yMax)
            => (path, new LayoutBox(xMin, yMin, xMax, yMax));
    }
}

// OptionsCatalogGraphics.cs
// OptionsCatalog: the Graphics page's rows (AddGraphics) (part of the partial OptionsCatalog; its tables and helpers are in OptionsCatalog.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.UI
{
    public static partial class OptionsCatalog
    {
        // ---- graphics ----
        /// <summary>All()'s Options > Graphics rows.</summary>
        static void AddGraphics(List<OptionDef> list)
        {
            // Remake: Low / Medium / High / Ultra set the preset options at once (Settings.ApplyPreset); the row shows the preset
            // the options match now, else Custom (picking Custom changes nothing).
            list.Add(Choice("graphicsPreset", OptionPage.Graphics, () => X("graphicsPreset", "Graphics preset"), true,
                () => new[] { Localization.Get(507), Localization.Get(508), Localization.Get(509), X("presetUltra", "Ultra"), X("presetCustom", "Custom") },
                CurrentPreset, i => Settings.ApplyPreset(i),
                () => X("graphicsPresetHelp", "Sets the render scale, effects, shadows and detail at once. Low suits phones and slower devices; High is the full look; Ultra puts every option at its most, for fast graphics cards.")));
            if (Bootstrap.HasDisplayOptions)
            {
                list.Add(Confirmed(Choice("displayMode", OptionPage.Graphics, () => X("displayMode", "Display mode"), true,
                    () => new[] { X("borderless", "Borderless"), X("fullscreen", "Fullscreen"), X("windowed", "Windowed") },
                    () => (int)Settings.DisplayMode, i => Settings.DisplayMode = (DisplayMode)i)));
                var sizes = Bootstrap.Resolutions();
                list.Add(Confirmed(Choice("resolution", OptionPage.Graphics, () => X("resolution", "Resolution"), false,
                    () => sizes.Select(r => $"{r.x} × {r.y}").Prepend(X("resolutionNative", "Display's own")).ToArray(),
                    () => { int i = sizes.IndexOf(Settings.Resolution); return i < 0 ? 0 : i + 1; },
                    i => Settings.Resolution = i <= 0 ? Vector2Int.zero : sizes[i - 1])));
            }
            var frameRate = Choice("frameRate", OptionPage.Graphics, () => X("frameRate", "Frame rate"), true,
                () => Vr.VrMode.Enabled && Vr.SteamFrameRuntime.IsBuild
                    ? Vr.SteamFrameRuntime.SupportedRefreshRates().Select(r => r.ToString("0.#") + " Hz").ToArray()
                    : Bootstrap.FrameRateChoices().Select(r => r == FrameRate.Uncapped ? X("fpsUncapped", "UNCAPPED") : r == FrameRate.VSync ? X("fpsVSync", "V-SYNC")
                                                                    : Settings.FrameRateLimit(r).ToString()).ToArray(),
                () => Vr.VrMode.Enabled && Vr.SteamFrameRuntime.IsBuild
                    ? (Vr.SteamFrameRuntime.SettingsRefreshRateIndex < 0
                        ? Mathf.Max(0, Vr.SteamFrameRuntime.SupportedRefreshRates().Count - 1)
                        : Vr.SteamFrameRuntime.SettingsRefreshRateIndex)
                    : Math.Max(0, Bootstrap.FrameRateChoices().IndexOf(Settings.FrameRate)),
                i =>
                {
                    if (Vr.VrMode.Enabled && Vr.SteamFrameRuntime.IsBuild)
                    {
                        var rates = Vr.SteamFrameRuntime.SupportedRefreshRates();
                        if (rates.Count > 0) Vr.SteamFrameRuntime.SettingsRefreshRateIndex = Mathf.Clamp(i, 0, rates.Count - 1);
                        Vr.SteamFrameRuntime.ApplyRefreshRate();
                    }
                    else
                    {
                        var l = Bootstrap.FrameRateChoices(); Settings.FrameRate = l[Math.Clamp(i, 0, l.Count - 1)];
                    }
                },
                () => X("frameRateHelp", "The maximum frames per second the game renders. V-Sync follows the display refresh rate."));
            list.Add(frameRate);
            var fold = Toggle("foldAwareLayout", OptionPage.Graphics, () => X("foldAwareLayout", "Fold-aware layout"), () => Settings.FoldAwareLayout, v => Settings.FoldAwareLayout = v);
            fold.description = () => X("foldAwareLayoutHelp", "Keeps controls and interface panels clear of a fold and camera region on supported phones.");
            fold.visible = () => Settings.IosDefaults;
            list.Add(fold);
            var heat = Toggle("adaptToHeat", OptionPage.Graphics, () => X("adaptToHeat", "Adapt to heat"), () => Settings.AdaptToHeat, v => Settings.AdaptToHeat = v);
            heat.description = () => X("adaptToHeatHelp", "Reduces rendering load gradually if the phone gets hot, then restores it gently when it cools.");
            heat.visible = () => Settings.IosDefaults;   // iOS only: the thermal state comes from DuoPostureCore (no Android source yet)
            list.Add(heat);
            // The original's Quality (504) in its parts: fire and smoke, fog, detail distance (Settings.FireSmoke etc.).
            var fireSmoke = Toggle("fireSmoke", OptionPage.Graphics, () => X("fireSmoke", "Fire and smoke"), () => Settings.FireSmoke, v => Settings.FireSmoke = v);
            fireSmoke.description = () => X("fireSmokeHelp", "Damaged ships trail smoke and fire, and ships and wrecks burn as they are destroyed.");
            list.Add(fireSmoke);
            var playerSmoke = Toggle("playerDamageSmoke", OptionPage.Graphics, () => X("playerDamageSmoke", "Smoke from your damaged ship"),
                () => Settings.PlayerDamageSmoke, v => Settings.PlayerDamageSmoke = v);
            playerSmoke.description = () => X("playerDamageSmokeHelp", "Below a third of its hull your ship trails smoke and fire like damaged enemies, until it is repaired. Off: only other ships smoke, as in the original.");
            playerSmoke.enabled = () => Settings.FireSmoke;
            list.Add(playerSmoke);
            var fog = Toggle("fog", OptionPage.Graphics, () => X("fog", "Fog"), () => Settings.Fog, v => Settings.Fog = v);
            fog.description = () => X("fogHelp", "The haze of the star systems that have it.");
            list.Add(fog);
            // Remake (#386): the muzzle flashes light up the ship, off by default.
            var muzzleLights = Toggle("muzzleLights", OptionPage.Graphics, () => X("muzzleLights", "Muzzle flash lights"), () => Settings.MuzzleLights, v => Settings.MuzzleLights = v);
            muzzleLights.description = () => X("muzzleLightsHelp", "Each shot of your guns briefly lights up your ship and what is close to it. Costs a little performance.");
            list.Add(muzzleLights);
            var fxLights = Toggle("fxLights", OptionPage.Graphics, () => X("fxLights", "Shot and explosion lights"), () => Settings.FxLights, v => Settings.FxLights = v);
            fxLights.description = () => X("fxLightsHelp", "Shots, missiles and explosions light up the ships and stations near them, the eight nearest at a time. Costs some performance.");
            list.Add(fxLights);
            var detailDistance = Choice("detailDistance", OptionPage.Graphics, () => X("detailDistance", "Detail distance"), true,
                () => new[] { Localization.Get(507), Localization.Get(508), Localization.Get(509), X("presetUltra", "Ultra") },
                () => Settings.DetailDistance, i => Settings.DetailDistance = i,
                () => X("detailDistanceHelp", "How far away ships, stations and asteroids keep their full detail before simpler models take over."));
            list.Add(detailDistance);
            // DLSS / FSR 2+ pick their own render resolution (the Upscaler quality below): no render scale while one is on.
            // MetalFX keeps the render scale (its input resolution; URP clamps it into MetalFX Temporal's supported range).
            bool DlssOrFsrOn() => Bootstrap.ActiveUpscaler == Settings.UpscalerDlss || Bootstrap.ActiveUpscaler == Settings.UpscalerFsrTemporal
                || Bootstrap.ActiveUpscaler == Settings.UpscalerXess;
            var renderScale = Choice("renderScale", OptionPage.Graphics, () => X("renderScale", "Render scale"), false,
                () => RenderScales.Select(Percent).ToArray(),
                () => Nearest(RenderScales, Settings.RenderScale > 0f ? Settings.RenderScale : Bootstrap.DefaultRenderScale),
                i => Settings.RenderScale = RenderScales[i]);
            renderScale.visible = () => !DlssOrFsrOn();
            list.Add(renderScale);
            // Only the upscalers this device runs (Android: FSR 1 needs GLES 3.1 / Vulkan, STP Vulkan; DLSS / FSR 2+: Windows
            // builds with the upscaler framework, the GPU and graphics API they need; MetalFX: macOS / iOS on Metal, UpscalerFramework). Asked again on every
            // refresh: DLSS / FSR are only known once URP has made its pipeline (the first frame), and the main menu builds
            // its rows before that.
            List<int> Upscalers()
            {
                var l = new List<int> { Settings.UpscalerOff };
                if (Bootstrap.FsrSupported) l.Add(Settings.UpscalerFsr);
                if (Bootstrap.StpSupported) l.Add(Settings.UpscalerStp);
                if (Bootstrap.DlssSupported) l.Add(Settings.UpscalerDlss);
                if (Bootstrap.FsrTemporalSupported) l.Add(Settings.UpscalerFsrTemporal);
                if (Bootstrap.XessSupported) l.Add(Settings.UpscalerXess);
                if (Bootstrap.MetalFxSpatialSupported) l.Add(Settings.UpscalerMetalFxSpatial);
                if (Bootstrap.MetalFxTemporalSupported) l.Add(Settings.UpscalerMetalFxTemporal);
                return l;
            }
            var upscalers = Upscalers();
            string UpscalerName(int u) => u switch
            {
                Settings.UpscalerFsr => "FSR 1",
                Settings.UpscalerStp => "STP",
                Settings.UpscalerDlss => "DLSS",
                Settings.UpscalerFsrTemporal => UpscalerFramework.BestFsrLabel ?? "FSR",
                Settings.UpscalerXess => "XeSS",
                Settings.UpscalerMetalFxSpatial => "MetalFX",
                Settings.UpscalerMetalFxTemporal => "MetalFX Temporal",
                _ => X("off", "Off"),
            };
            if (upscalers.Count > 1 || UpscalerFramework.Compiled)
                list.Add(Choice("upscaler", OptionPage.Graphics, () => X("upscaler", "Upscaler"), true,
                    () => Upscalers().Select(UpscalerName).ToArray(),
                    () => Math.Max(0, Upscalers().IndexOf(Bootstrap.ActiveUpscaler)),
                    i => { var l = Upscalers(); Settings.Upscaler = l[Math.Clamp(i, 0, l.Count - 1)]; },
                    () => Bootstrap.ActiveUpscaler switch
                    {
                        Settings.UpscalerFsr => X("upscalerFsr", "AMD FSR 1: sharp upscaling from the render scale"),
                        Settings.UpscalerStp => X("upscalerStp", "Unity STP: temporal anti-aliasing and upscaling; replaces MSAA"),
                        Settings.UpscalerDlss => X("upscalerDlss", "NVIDIA DLSS: AI upscaling and anti-aliasing; replaces MSAA"),
                        Settings.UpscalerFsrTemporal => string.Format(X("upscalerFsrTemporal", "AMD {0}: temporal upscaling and anti-aliasing; replaces MSAA"),
                            UpscalerFramework.BestFsrLabel ?? "FSR"),
                        Settings.UpscalerXess => X("upscalerXess", "Intel XeSS: AI upscaling and anti-aliasing on any recent graphics card; replaces MSAA"),
                        Settings.UpscalerMetalFxSpatial => X("upscalerMetalFxSpatial", "Apple MetalFX Spatial: sharp upscaling from the render scale"),
                        Settings.UpscalerMetalFxTemporal => X("upscalerMetalFxTemporal", "Apple MetalFX Temporal: temporal upscaling and anti-aliasing; replaces MSAA"),
                        _ => X("upscalerOff", "Plain scaling from the render scale"),
                    }));
            // DLSS / FSR 2+: the render resolution by quality mode, in place of the render scale; only while one of them is on (in
            // builds with the framework).
            if (UpscalerFramework.Compiled)
            {
                var quality = Choice("upscalerQuality", OptionPage.Graphics, () => X("upscalerQuality", "Upscaler quality"), false,
                    () => new[] { X("upscalerNative", "Native (DLAA / native AA)"), X("upscalerQ", "Quality"), X("upscalerB", "Balanced"),
                                  X("upscalerP", "Performance"), X("upscalerUP", "Ultra performance") },
                    () => Settings.UpscalerQuality, i => Settings.UpscalerQuality = i,
                    () => X("upscalerQualityHelp", "The resolution DLSS / FSR render at: from native down to a third."));
                quality.visible = DlssOrFsrOn;
                list.Add(quality);
                // Remake (2026-11-20, the user's request): DLSS's model ("render preset") in place of NVIDIA's pick for the
                // quality mode: Default, then the letters that mode offers (UpscalerFramework.DlssPresets); only with DLSS on.
                List<int> DlssPresets() => UpscalerFramework.DlssPresets(Settings.UpscalerQuality);
                var dlssPreset = Choice("dlssPreset", OptionPage.Graphics, () => X("dlssPreset", "DLSS preset"), false,
                    () => DlssPresets().Select(p => p == 0 ? X("dlssPresetDefault", "Default") : UpscalerFramework.DlssPresetName(p)).ToArray(),
                    () => Math.Max(0, DlssPresets().IndexOf(Settings.DlssPreset)),
                    i => { var l = DlssPresets(); Settings.DlssPreset = l[Math.Clamp(i, 0, l.Count - 1)]; },
                    () =>
                    {
                        string help = X("dlssPresetHelp", "The DLSS model. Default: NVIDIA's choice for the quality mode. The letters are NVIDIA's presets: newer ones are usually sharper and steadier in motion, and some cost more.");
                        int picked = DlssPresets().Contains(Settings.DlssPreset) ? Settings.DlssPreset : 0;
                        string about = UpscalerFramework.DlssPresetExplanation(picked);
                        return string.IsNullOrEmpty(about) ? help : help + " " + UpscalerFramework.DlssPresetName(picked) + ": " + about;
                    });
                dlssPreset.visible = () => Bootstrap.ActiveUpscaler == Settings.UpscalerDlss;
                list.Add(dlssPreset);
                // FSR 4 Lite (remake, 2026-11-16, the user's request; docs/notes/options.md "FSR on Linux"): AMD's smaller FSR 4
                // model, where FSR 4 runs through ffx-vk-linux (Linux); the row only while FSR 4 is the upscaler there.
                var fsr4Lite = Toggle("fsr4Lite", OptionPage.Graphics, () => "FSR 4 Lite", () => Settings.Fsr4Lite, v => Settings.Fsr4Lite = v);
                fsr4Lite.description = () => X("fsr4LiteHelp", "FSR 4's smaller model, made by AMD for integrated graphics: faster, at some cost in image quality.");
                fsr4Lite.visible = () => Bootstrap.ActiveUpscaler == Settings.UpscalerFsrTemporal && UpscalerFramework.Fsr4LiteAvailable;
                list.Add(fsr4Lite);
            }
            // NVIDIA DLSS Frame Generation and Reflex (remake, 2026-11-20, the user's request; docs/notes/options.md "Frame
            // generation"): Windows D3D12 players on NVIDIA cards, in builds with the plugin and Streamline's DLLs. The
            // multipliers are the GPU's (2x alone on RTX 40, more on RTX 50), Dynamic where the driver has it; turning one
            // on for the first time takes a restart, and the help says so.
            var frameGeneration = Choice("frameGeneration", OptionPage.Graphics, () => X("frameGeneration", "Frame generation"), true,
                FrameGeneration.Choices, FrameGeneration.ChoiceIndex, FrameGeneration.SetChoice, FrameGeneration.Help);
            frameGeneration.visible = () => FrameGeneration.AnyOffered;
            list.Add(frameGeneration);
            // AMD FSR frame generation (remake, 2026-11-20, the user's request; docs/notes/options.md "FSR frame
            // generation"): the other provider, on any GPU. Where both can run (an NVIDIA card) this row picks; a
            // start's choice, like turning frame generation on.
            var provider = Choice("frameGenerationProvider", OptionPage.Graphics, () => X("frameGenerationProvider", "Frame generation type"), true,
                () => new[] { "NVIDIA DLSS", "AMD FSR" },
                () => Settings.FrameGenerationProvider, i => Settings.FrameGenerationProvider = i,
                () => X("frameGenerationProviderHelp", "Which technology makes the extra frames. NVIDIA DLSS needs a GeForce RTX 40 series card or newer; AMD FSR runs on any recent graphics card. Changing it takes a restart."));
            provider.visible = () => FrameGeneration.Offered && FrameGeneration.FsrOffered;
            list.Add(provider);
            // Dynamic's target: the display's refresh rate, or a frame rate of the player's (DLSSGOptions.dynamicTargetFrameRate).
            int[] targets = { 0, 60, 90, 120, 144, 165, 240, 360 };
            var frameTarget = Choice("frameGenerationTarget", OptionPage.Graphics, () => X("frameGenerationTarget", "Frame generation target"), false,
                () => targets.Select(t => t == 0 ? X("frameGenerationTargetDisplay", "Display's refresh rate") : t + " FPS").ToArray(),
                () => Math.Max(0, Array.IndexOf(targets, Settings.FrameGenerationTarget)),
                i => Settings.FrameGenerationTarget = targets[Math.Clamp(i, 0, targets.Length - 1)],
                () => X("frameGenerationTargetHelp", "The frame rate Dynamic frame generation aims for: it makes as many frames as that takes. With V-Sync on it follows the display."));
            frameTarget.visible = () => FrameGeneration.Offered && !FrameGeneration.UsesFsr && Settings.FrameGeneration == Settings.FrameGenerationDynamic;
            list.Add(frameTarget);
            var reflex = Choice("reflex", OptionPage.Graphics, () => "NVIDIA Reflex", true,
                () => new[] { X("off", "Off"), X("on", "On"), X("reflexBoost", "On + Boost") },
                () => Settings.Reflex, i => Settings.Reflex = i, FrameGeneration.ReflexHelp);
            reflex.visible = () => FrameGeneration.Offered;
            list.Add(reflex);
            // AMD Anti-Lag 2 (remake, 2026-11-20, the user's request; docs/notes/options.md "Anti-Lag 2"): Reflex's
            // counterpart on Radeon cards; the row only where the driver has it.
            var antiLag = Toggle("antiLag", OptionPage.Graphics, () => "AMD Anti-Lag 2", () => Settings.AntiLag, v => Settings.AntiLag = v);
            antiLag.description = () => X("antiLagHelp", "AMD Anti-Lag 2: the driver paces the game's frames for less delay between your input and the picture.");
            antiLag.visible = () => FrameGeneration.AntiLagOffered;
            list.Add(antiLag);
            // NVIDIA DLSS neural rendering ("DLSS 5"; remake, 2026-11-20, the user's request; docs/notes/options.md "Neural
            // rendering"): only where the GPU runs it (RTX 50 and up, NVIDIA's own check) and its DLLs are beside the plugin.
            // Its strengths and quality are the plugin's own options; all of them change in a running game.
            var neural = Toggle("neuralRendering", OptionPage.Graphics, () => X("neuralRendering", "Neural rendering (DLSS 5)"),
                () => Settings.NeuralRendering, v => Settings.NeuralRendering = v);
            neural.description = FrameGeneration.NeuralHelp;
            neural.visible = () => FrameGeneration.NeuralOffered;
            list.Add(neural);
            bool NeuralOn() => FrameGeneration.NeuralOffered && Settings.NeuralRendering;
            string StrengthHelp() => X("neuralRenderingStrengthHelp", "How strongly neural rendering changes this part of the picture. 100 % is NVIDIA's default.");
            foreach (var (id, key, english, get, set) in new (string, string, string, Func<float>, Action<float>)[]
            {
                ("neuralRenderingIntensity", "neuralRenderingIntensity", "Neural rendering: intensity", () => Settings.NeuralRenderingIntensity, v => Settings.NeuralRenderingIntensity = v),
                ("neuralRenderingTone", "neuralRenderingTone", "Neural rendering: lighting", () => Settings.NeuralRenderingTone, v => Settings.NeuralRenderingTone = v),
                ("neuralRenderingStructure", "neuralRenderingStructure", "Neural rendering: detail", () => Settings.NeuralRenderingStructure, v => Settings.NeuralRenderingStructure = v),
                ("neuralRenderingSkin", "neuralRenderingSkin", "Neural rendering: skin detail", () => Settings.NeuralRenderingSkin, v => Settings.NeuralRenderingSkin = v),
            })
            {
                var strength = Slider(id, OptionPage.Graphics, () => X(key, english), 0f, 1f, get, set, Percent);
                strength.description = StrengthHelp;
                strength.visible = NeuralOn;
                list.Add(strength);
            }
            var neuralQuality = Choice("neuralRenderingQuality", OptionPage.Graphics, () => X("neuralRenderingQuality", "Neural rendering: quality"), true,
                () => new[] { X("upscalerP", "Performance"), X("upscalerB", "Balanced"), X("upscalerQ", "Quality") },
                () => Settings.NeuralRenderingQuality, i => Settings.NeuralRenderingQuality = i,
                () => X("neuralRenderingQualityHelp", "Quality looks best; Performance costs the least frame time."));
            neuralQuality.visible = NeuralOn;
            list.Add(neuralQuality);
            // NVIDIA Image Scaling's sharpening and RTX Dynamic Vibrance (remake, 2026-11-20, the user's request;
            // docs/notes/options.md "Image Scaling and Dynamic Vibrance"): Streamline's two filters of the finished
            // picture, where their DLLs are in the build and the GPU runs them. Like frame generation, the first one
            // turned on takes a restart (Streamline starts with the game).
            var nis = Slider("nisSharpness", OptionPage.Graphics, () => X("nisSharpness", "NVIDIA Image Scaling sharpening"), 0f, 1f,
                () => Settings.NisSharpness, v => Settings.NisSharpness = v, v => v <= 0.005f ? X("off", "Off") : Percent(v));
            nis.fromShown = v => v / 100f;
            nis.description = () => FrameGeneration.PictureHelp(X("nisSharpnessHelp", "Sharpens the finished picture with NVIDIA Image Scaling's filter. Useful with DLSS, which has no sharpening of its own."));
            nis.visible = () => FrameGeneration.SharpeningOffered;
            list.Add(nis);
            // Remake (#334): AMD's Contrast Adaptive Sharpening, on every GPU (Visuals.SharpenPass).
            var sharpening = Slider("sharpening", OptionPage.Graphics, () => X("sharpening", "Sharpening"), 0f, 1f,
                () => Settings.Sharpening, v => Settings.Sharpening = v, v => v <= 0.005f ? X("off", "Off") : Percent(v));
            sharpening.fromShown = v => v / 100f;
            sharpening.description = () => X("sharpeningHelp", "Sharpens the finished picture with AMD's Contrast Adaptive Sharpening, on any graphics card. Edges get crisper without halos. Not with HDR.");
            sharpening.visible = () => !Vr.SteamFrameRuntime.IsBuild;
            list.Add(sharpening);
            var vibrance = Toggle("dynamicVibrance", OptionPage.Graphics, () => "RTX Dynamic Vibrance", () => Settings.DynamicVibrance, v => Settings.DynamicVibrance = v);
            vibrance.description = () => FrameGeneration.PictureHelp(X("dynamicVibranceHelp", "NVIDIA's AI filter for more vivid colours, without crushing the details the way plain saturation does. GeForce RTX cards."));
            vibrance.visible = () => FrameGeneration.VibranceOffered;
            list.Add(vibrance);
            bool VibranceOn() => FrameGeneration.VibranceOffered && Settings.DynamicVibrance;
            var vibranceIntensity = Slider("dynamicVibranceIntensity", OptionPage.Graphics, () => X("dynamicVibranceIntensity", "Dynamic Vibrance: intensity"), 0f, 1f,
                () => Settings.DynamicVibranceIntensity, v => Settings.DynamicVibranceIntensity = v, Percent);
            vibranceIntensity.description = () => X("dynamicVibranceIntensityHelp", "How strongly the filter works on the picture. 50 % is NVIDIA's default.");
            vibranceIntensity.visible = () => FrameGeneration.VibranceOffered;
            vibranceIntensity.enabled = VibranceOn;
            list.Add(vibranceIntensity);
            var vibranceSaturation = Slider("dynamicVibranceSaturation", OptionPage.Graphics, () => X("dynamicVibranceSaturation", "Dynamic Vibrance: saturation"), 0f, 1f,
                () => Settings.DynamicVibranceSaturation, v => Settings.DynamicVibranceSaturation = v, Percent);
            vibranceSaturation.description = () => X("dynamicVibranceSaturationHelp", "How much colour it adds. 25 % is NVIDIA's default.");
            vibranceSaturation.visible = () => FrameGeneration.VibranceOffered;
            vibranceSaturation.enabled = VibranceOn;
            list.Add(vibranceSaturation);
            // MSAA with a temporal upscaler on (STP, DLSS, FSR 2+, MetalFX Temporal): its anti-aliasing takes the place, so the row
            // is greyed out (a player's request: with DLAA it read as if it did something) and says why.
            var msaa = Choice("msaa", OptionPage.Graphics, () => X("antiAliasing", "Anti-aliasing"), true,
                () => new[] { X("off", "Off"), "MSAA 2×", "MSAA 4×", "MSAA 8×" },
                () => Bootstrap.IsTemporal(Bootstrap.ActiveUpscaler) ? 0
                    : Math.Max(0, Array.IndexOf(MsaaSamples, Settings.Msaa > 0 ? Settings.Msaa : Bootstrap.DefaultMsaa)),
                i =>
                {
                    if (i > 0 && Bootstrap.IsTemporal(Bootstrap.ActiveUpscaler)) Settings.Upscaler = Settings.UpscalerOff;
                    // URP's TAA needs MSAA off: the Post-process AA option's TAA goes back to SMAA
                    if (i > 0 && Settings.PostAntialiasing == Settings.PostAaTaa) Settings.PostAntialiasing = Settings.PostAaSmaa;
                    Settings.Msaa = MsaaSamples[i];
                },
                () => Bootstrap.IsTemporal(Bootstrap.ActiveUpscaler)
                    ? X("msaaByUpscaler", "The upscaler does the anti-aliasing: turn it off to use MSAA")
                    : X("msaaHelp", "Smooths the jagged edges of models. More samples look smoother and cost more."));
            msaa.enabled = () => !Bootstrap.IsTemporal(Bootstrap.ActiveUpscaler);
            list.Add(msaa);
            // Remake: the finished image's anti-aliasing on the screen cameras (Visuals.ScreenAntialiasing): SMAA as the scenes
            // had it, FXAA (cheaper, softer; the Low preset), TAA or none. On top of MSAA, and of a temporal upscaler as before.
            // URP's TAA needs MSAA off: picking TAA turns MSAA off, picking MSAA takes TAA back to SMAA; under a temporal
            // upscaler TAA draws as SMAA (the upscaler anti-aliases) and the help says so.
            // (hidden while Visuals.ScreenAntialiasing.Disabled: post-process AA is out of the game for now)
            if (!GoF2Remake.Visuals.ScreenAntialiasing.Disabled)
            list.Add(Choice("postAa", OptionPage.Graphics, () => X("postAntiAliasing", "Post-process AA"), true,
                () => new[] { "SMAA", "FXAA", "TAA", X("off", "Off") },
                () => Settings.PostAntialiasing,
                i =>
                {
                    if (i == Settings.PostAaTaa && (Settings.Msaa > 0 ? Settings.Msaa : Bootstrap.DefaultMsaa) > 1) Settings.Msaa = 1;
                    Settings.PostAntialiasing = i;
                },
                () => Settings.PostAntialiasing switch
                {
                    Settings.PostAaFxaa => X("postAaFxaa", "FXAA: the cheapest edge smoothing of the whole image, a little softer than SMAA."),
                    Settings.PostAaTaa => Bootstrap.IsTemporal(Bootstrap.ActiveUpscaler)
                        ? X("postAaTaaByUpscaler", "The upscaler already smooths over several frames: SMAA is used instead of TAA.")
                        : X("postAaTaa", "TAA: smooths edges over several frames, the steadiest on thin parts; fast motion can smear. Turns MSAA off."),
                    Settings.PostAaOff => X("postAaOff", "No smoothing of the finished image; MSAA still smooths the models' edges."),
                    _ => X("postAaSmaa", "SMAA: smooths every edge of the finished image, sharper than FXAA. Stations use temporal AA where they can."),
                }));
            // Remake: the textures' mipmap levels skipped on loading (Settings.TextureQuality); less memory on phones.
            var textureQuality = Choice("textureQuality", OptionPage.Graphics, () => X("textureQuality", "Texture quality"), true,
                () => new[] { X("textureFull", "Full"), X("textureHalf", "Half"), X("textureQuarter", "Quarter") },
                () => Settings.TextureQuality, i => Settings.TextureQuality = i,
                () => X("textureQualityHelp", "Half and Quarter load smaller textures: less memory and faster on phones, a little blurrier up close."));
            list.Add(textureQuality);
            list.Add(Choice("textureFiltering", OptionPage.Graphics, () => X("textureFiltering", "Texture filtering"), true,
                () => new[] { X("filterBilinear", "Bilinear"), X("filterAnisotropic", "Anisotropic"), X("filterForced", "Forced"), X("filterForced16", "Forced 16×") },
                () => Settings.TextureFiltering, i => Settings.TextureFiltering = i,
                () => X("textureFilteringHelp", "Keeps surfaces seen at a slant sharp. Anisotropic: where a texture asks for it; Forced: every texture; 16×: the sharpest.")));
            list.Add(Choice("brightness", OptionPage.Graphics, () => Localization.Get(503), true,
                () => new[] { Localization.Get(513), Localization.Get(514), Localization.Get(515) },
                () => Settings.Brightness, i => Settings.Brightness = i));
            // Remake (2026-11-20, the user's request; docs/notes/options.md "HDR"): HDR display output and URP's HDR
            // tonemapping parameters. Desktop players and phones; the row is greyed out until the display has HDR on in Windows
            // (a phone: without an HDR screen).
            if (Bootstrap.HasHdrOptions)
            {
                var hdr = Toggle("hdr", OptionPage.Graphics, () => "HDR", () => Settings.Hdr, v => Settings.Hdr = v);
                hdr.description = () => Bootstrap.HdrAvailable
                    ? Bootstrap.HdrNeedsRestart
                        ? X("hdrRestartHelp", "HDR output: brighter highlights and deeper colours on an HDR display. While frame generation runs, a change takes effect at the next start.")
                        : X("hdrHelp", "HDR output: brighter highlights and deeper colours on an HDR display.")
                    : Application.isMobilePlatform ? X("hdrUnavailablePhone", "HDR output. This screen doesn't support HDR.")
                    : X("hdrUnavailable", "HDR output. Turn on HDR for this display in Windows' display settings first.");
                hdr.enabled = () => Bootstrap.HdrAvailable && Bootstrap.HdrSwitchable;
                list.Add(hdr);
                bool HdrOn() => Settings.Hdr && Bootstrap.HdrAvailable;
                string Nits(float v) => $"{Mathf.RoundToInt(v)} nits";
                var paperWhite = Slider("hdrPaperWhite", OptionPage.Graphics, () => X("hdrPaperWhite", "HDR paper white"), 80f, 400f,
                    () => Settings.HdrPaperWhite, v => Settings.HdrPaperWhite = Mathf.Round(v / 10f) * 10f, Nits);
                paperWhite.description = () => X("hdrPaperWhiteHelp", "How bright white is: the interface and the scene's overall brightness. Around 200 nits suits most rooms.");
                paperWhite.enabled = HdrOn;
                list.Add(paperWhite);
                var detect = Toggle("hdrDetectLimits", OptionPage.Graphics, () => X("hdrDetectLimits", "HDR: use the display's limits"),
                    () => Settings.HdrDetectLimits, v => Settings.HdrDetectLimits = v);
                detect.description = () => X("hdrDetectLimitsHelp", "The peak brightness and black level the display reports. Off: set them yourself below.");
                detect.enabled = HdrOn;
                list.Add(detect);
                var peak = Slider("hdrPeak", OptionPage.Graphics, () => X("hdrPeak", "HDR peak brightness"), 400f, 4000f,
                    () => Settings.HdrPeak, v => Settings.HdrPeak = Mathf.Round(v / 50f) * 50f, Nits);
                peak.description = () => X("hdrPeakHelp", "The brightest your display gets. Too high clips the highlights; too low dulls them.");
                peak.enabled = () => HdrOn() && !Settings.HdrDetectLimits;
                list.Add(peak);
                var black = Slider("hdrBlack", OptionPage.Graphics, () => X("hdrBlack", "HDR black level"), 0f, 0.5f,
                    () => Settings.HdrBlack, v => Settings.HdrBlack = Mathf.Round(v * 200f) / 200f, v => $"{v:0.000} nits");
                black.description = () => X("hdrBlackHelp", "The darkest your display gets. 0.005 suits OLED; raise it for an LCD's glowing black.");
                black.enabled = () => HdrOn() && !Settings.HdrDetectLimits;
                list.Add(black);
                var tonemapping = Choice("hdrTonemapping", OptionPage.Graphics, () => X("hdrTonemapping", "HDR tonemapping"), true,
                    () => new[] { X("hdrTonemapNone", "None"), "Neutral", "ACES" },
                    () => Settings.HdrTonemapping, i => Settings.HdrTonemapping = i,
                    () => X("hdrTonemappingHelp", "How the picture's brightness is fitted to the display. Neutral keeps the game's colours; ACES is a filmic look with more contrast; None leaves the highlights as they are."));
                tonemapping.enabled = HdrOn;
                list.Add(tonemapping);
                var aces = Choice("hdrAcesPreset", OptionPage.Graphics, () => X("hdrAcesPreset", "HDR ACES display"), true,
                    () => new[] { "1000 nits", "2000 nits", "4000 nits" },
                    () => Settings.HdrAcesPreset, i => Settings.HdrAcesPreset = i,
                    () => X("hdrAcesPresetHelp", "The display brightness ACES is made for: the one nearest your display's peak."));
                aces.enabled = () => HdrOn() && Settings.HdrTonemapping == 2;
                list.Add(aces);
                var reduction = Choice("hdrRangeReduction", OptionPage.Graphics, () => X("hdrRangeReduction", "HDR range reduction"), true,
                    () => new[] { "BT.2390", "Reinhard" },
                    () => Settings.HdrRangeReduction, i => Settings.HdrRangeReduction = i,
                    () => X("hdrRangeReductionHelp", "How Neutral rolls off brightness past the display's peak. BT.2390 is the broadcast standard; Reinhard is softer."));
                reduction.enabled = () => HdrOn() && Settings.HdrTonemapping == 1;
                list.Add(reduction);
                var hue = Slider("hdrHueShift", OptionPage.Graphics, () => X("hdrHueShift", "HDR hue shift"), 0f, 1f,
                    () => Settings.HdrHueShift, v => Settings.HdrHueShift = v, Percent);
                hue.description = () => X("hdrHueShiftHelp", "How far very bright colours may drift toward white. 0 % keeps every hue.");
                hue.enabled = () => HdrOn() && Settings.HdrTonemapping == 1;
                list.Add(hue);
                // The calibration screen (UI.HdrCalibration): a test pattern to set the peak and paper white by eye.
                list.Add(new OptionDef
                {
                    id = "hdrCalibrate", page = OptionPage.Graphics, kind = OptionKind.Button,
                    label = () => X("hdrCalibrate", "HDR calibration…"),
                    description = () => X("hdrCalibrateHelp", "A test pattern for setting the peak brightness and paper white by eye. HDR has to be on (and applied)."),
                    visible = () => Bootstrap.HdrActive,
                    action = () => HdrCalibration.Show(OptionControl.Pressing?.Root),
                });
            }
            // Remake: the remake's bloom (the HDR glow of lights and effects), the original's (every bright pixel, ClassicBloomPass)
            // or both (#45).
            var bloom = Choice("bloom", OptionPage.Graphics, () => X("bloom", "Bloom"), true,
                () => new[] { X("off", "Off"), X("bloomRemake", "Remake"), X("bloomOriginal", "Original"), X("bloomBoth", "Both") },
                () => Mathf.Clamp(Settings.BloomStyle, 0, 3), i => Settings.BloomStyle = i);
            bloom.visible = () => !Vr.SteamFrameRuntime.IsBuild;
            list.Add(bloom);
            // Remake (a player's wish, 2026-10-18): the remake bloom's strength, shown with Remake and Both.
            var bloomStrength = Slider("bloomStrength", OptionPage.Graphics, () => X("bloomStrength", "Bloom strength"), 0.25f, 2f,
                () => Settings.BloomStrength, v => Settings.BloomStrength = v, Percent);
            bloomStrength.description = () => X("bloomStrengthHelp", "How strong the Remake glow is. The Original glow stays as it is.");
            bloomStrength.enabled = () => Settings.Bloom;
            bloomStrength.visible = () => !Vr.SteamFrameRuntime.IsBuild;
            list.Add(bloomStrength);
            // Remake (players' request 2026-11): motion blur by shutter angle and its samples (Settings.ShutterAngle,
            // Bootstrap.ApplyPostProcessing). Steps of 15 deg.
            var motionBlur = Slider("shutterAngle", OptionPage.Graphics, () => X("motionBlur", "Motion blur"), 0f, 720f,
                () => Settings.ShutterAngle, v => Settings.ShutterAngle = Mathf.Round(v / 15f) * 15f,
                v => v < 7.5f ? X("off", "Off") : $"{Mathf.RoundToInt(v)}°");
            motionBlur.description = () => X("motionBlurHelp", "Blurs what moves fast across the screen, by shutter angle: how much of each frame's movement is smeared. 180° is a film camera's; your ship stays sharp.");
            list.Add(motionBlur);
            var motionBlurSamples = Choice("motionBlurSamples", OptionPage.Graphics, () => X("motionBlurSamples", "Motion blur samples"), true,
                () => new[] { "4", "6", "8" },
                () => Settings.MotionBlurSamples, i => Settings.MotionBlurSamples = i,
                () => X("motionBlurSamplesHelp", "More samples make smoother streaks and cost more."));
            motionBlurSamples.enabled = () => Settings.ShutterAngle > 0f;
            list.Add(motionBlurSamples);
            // Remake: the hangar ships' contact shadows (HangarShipShadow); fewer for slower devices.
            list.Add(Choice("hangarShadows", OptionPage.Graphics, () => X("hangarShadows", "Hangar ship shadows"), true,
                () => new[] { X("off", "Off"), X("hangarShadowsPlayer", "Player ship only"), X("hangarShadowsAll", "All ships") },
                () => Settings.HangarShadows, i => Settings.HangarShadows = i));
            // Remake: levels of detail (AutoLods); on by default.
            var lods = Toggle("lods", OptionPage.Graphics, () => X("lods", "Levels of detail"), () => Settings.Lods, v => Settings.Lods = v);
            lods.description = () => X("lodsHelp", "Faraway ships, stations and other objects are drawn with fewer triangles, for a smoother frame rate. Off: every model at full detail.");
            list.Add(lods);
            var hangarDof = Toggle("hangarDof", OptionPage.Graphics, () => X("hangarDof", "Hangar depth of field"),
                () => Settings.HangarDepthOfField, v => Settings.HangarDepthOfField = v);
            hangarDof.description = () => X("hangarDofHelp", "In the hangar your ship stays sharp and the room behind it blurs.");
            list.Add(hangarDof);
            // Remake (the user's request, 2026-11-05): the station rooms' robots (StationLevel.ApplyRobotOptions).
            var hangarRobots = Toggle("hangarRobots", OptionPage.Graphics, () => X("hangarRobots", "Hangar robots"),
                () => Settings.HangarRobots, v => Settings.HangarRobots = v);
            hangarRobots.description = () => X("hangarRobotsHelp", "Service robots fly through the Terran and Nivelian hangars.");
            list.Add(hangarRobots);
            var barRobots = Toggle("barRobots", OptionPage.Graphics, () => X("barRobots", "Bar robots"),
                () => Settings.BarRobots, v => Settings.BarRobots = v);
            barRobots.description = () => X("barRobotsHelp", "The robots at work in the Terran and Vossk bars.");
            list.Add(barRobots);
            list.Add(Toggle("lensFlare", OptionPage.Graphics, () => X("lensFlare", "Lens flare"), () => Settings.LensFlare, v => Settings.LensFlare = v));
            var liveSkies = Toggle("liveSkies", OptionPage.Graphics, () => X("liveSkies", "Live mod skies"), () => Settings.LiveSkies, v => Settings.LiveSkies = v);
            liveSkies.description = () => X("liveSkiesHelp", "Mod skies that come with their own shader (such as Chorus's) drawn live, sharp at any resolution. Off: their baked image, lighter on phones. From the next orbit.");
            list.Add(liveSkies);
            // Remake (2026-11-14, the user's request): how the game's own skies are drawn (Settings.SkyStyle, World.GoF2SkyLayers).
            var skyStyle = Choice("skyStyle", OptionPage.Graphics, () => X("skyStyle", "Skies"), false,
                () => new[] { X("skyOriginal", "Original"), X("skyEnhanced", "Enhanced"), X("skyEs2", "EVERSPACE 2 style"), X("skyCombined", "Combined") },
                () => Settings.SkyStyle, i => Settings.SkyStyle = i);
            skyStyle.description = () => X("skyStyleHelp", "Enhanced: sharp stars at any resolution and the nebulae upscaled by an AI model (Real-ESRGAN), a slight improvement. EVERSPACE 2 style: the skies rebuilt from tinted nebula layers, clustered stars and a glowing band. Combined: both. The enhanced looks invent detail the original art doesn't have. From the next orbit.");
            list.Add(skyStyle);
            // Remake (2026-11-14, the user's request): EVERSPACE 2's local nebulae in the base game (World.NebulaClouds).
            var nebulaClouds = Toggle("nebulaClouds", OptionPage.Graphics, () => X("nebulaClouds", "Nebula clouds"), () => Settings.NebulaClouds, v => Settings.NebulaClouds = v);
            nebulaClouds.description = () => X("nebulaCloudsHelp", "Clouds of gas round the orbits, in the colours of their system's nebula, that you fly through and past. Not in the original. From the next orbit.");
            list.Add(nebulaClouds);
            list.Add(Toggle("npcPlayerEngines", OptionPage.Graphics, () => X("npcPlayerEngines", "Other ships' engines like yours"),
                () => Settings.NpcPlayerEngines, v => Settings.NpcPlayerEngines = v));
            // Remake: the planets as the rebuilt 3D spheres (World.RebuiltPlanets); on by default.
            // Remake (docs/notes/player-assets.md "Packs"): a build without the originals takes the separately distributed packs
            // (the HD pack: HD textures, skies, 3D planets) from here too, not only on the first start's setup screen
            list.Add(new OptionDef
            {
                id = "addPack", page = OptionPage.Graphics, kind = OptionKind.Button, menuOnly = true,
                label = () => X("addPack", "Add a pack…"),
                description = () =>
                {
                    if (OriginalPacks.LastAdded != null) return OriginalPacks.LastAdded;
                    var kept = OriginalPacks.Kept(OriginalPacks.Folder);
                    return kept.Count == 0 ? X("addPackHelp", "A pack brings what your copy of the game lacks, or the HD textures, skies and 3D planets.")
                                           : string.Format(X("addPackKept", "Packs: {0}"), string.Join(", ", kept.ConvertAll(k => k.title ?? k.name)));
                },
                visible = () => Modding.ModImport.Available && !OriginalSetup.BuiltIn,
                action = () =>
                {
                    var row = OptionControl.Pressing?.Root;
                    OriginalPacks.Add(X("addPack", "Add a pack…"), (_, hd) =>
                    {
                        if (hd != null) HdWindow.Show(row, hd);   // (the HD pack: installed by the HD window, not kept)
                        OptionControl.RefreshShown();
                    });
                },
            });
            // Remake (docs/notes/player-assets.md "HD resources", the user's request 2026-11-15): the HD pack supplied, kept in
            // a folder of its own and used over the copy's files (switchable), or written over the copy for space.
            list.Add(new OptionDef
            {
                id = "hdResourcesWindow", page = OptionPage.Graphics, kind = OptionKind.Button, menuOnly = true,
                label = () => X("hdResourcesWindow", "HD resources…"),
                description = () => GameContent.HdInstalled
                    ? X("hdResourcesApart", "Installed in a folder of their own, beside your copy: replace the originals with them (for space) or remove them.")
                    : OriginalPacks.HdInCopy(GameContent.Root)
                        ? X("hdResourcesInCopy", "Written over your converted copy (converting it again removes them). Supply a newer HD pack here.")
                        : X("hdResourcesNone", "Not installed: the separately distributed HD pack brings higher-resolution textures, the upscaled skies and the 3D planets."),
                visible = () => !OriginalSetup.BuiltIn && GameContent.Installed,
                action = () => HdWindow.Show(OptionControl.Pressing?.Root),
            });
            var useHd = Toggle("hdResources", OptionPage.Graphics, () => X("hdResources", "Use the HD resources"),
                () => Settings.HdResources, v => Settings.HdResources = v);
            useHd.description = () => X("hdResourcesHelp", "Off: your copy's own textures and skies (the HD folder stays). From the next start.");
            useHd.visible = () => !OriginalSetup.BuiltIn && GameContent.HdInstalled;
            useHd.menuOnly = true;
            list.Add(useHd);
            var rebuiltPlanets = Toggle("rebuiltPlanets", OptionPage.Graphics, () => X("rebuiltPlanets", "3D planets"),
                () => Settings.RebuiltPlanets, v => Settings.RebuiltPlanets = v);
            rebuiltPlanets.description = () => X("rebuiltPlanetsHelp", "The planets in orbit, on the star map and in slipstream are lit 3D spheres rebuilt from the original planet images. Off: the original flat images. From the next orbit or star map view.");
            list.Add(rebuiltPlanets);
            // Remake (#340, behind a switch 2026-11-19): the emergency shield's PC version look and the subtler cloak
            // (Settings.RemasteredEffects, the shader global _GoF2RemasteredFx).
            var remasteredFx = Toggle("remasteredEffects", OptionPage.Graphics, () => X("remasteredEffects", "Remastered shield and cloak"),
                () => Settings.RemasteredEffects, v => Settings.RemasteredEffects = v);
            remasteredFx.description = () => X("remasteredEffectsHelp", "The emergency system's shield shows the PC version's energy bands and bends the view behind it further; the cloak bends what shows through it half as far, finer at today's resolutions. Off: the original's effects.");
            list.Add(remasteredFx);
            list.Add(Slider("fov", OptionPage.Graphics, () => X("fov", "Field of view"), 55f, 95f,
                () => Settings.FieldOfView, v => Settings.FieldOfView = Mathf.Round(v), v => $"{Mathf.RoundToInt(v)}°"));
            list.Add(Slider("cameraShake", OptionPage.Graphics, () => X("cameraShake", "Camera shake"), 0f, 1f,
                () => Settings.CameraShake, v => Settings.CameraShake = v, Percent));
            list.Add(Choice("chaseCamera", OptionPage.Graphics, () => X("chaseCamera", "Chase camera"), true,
                () => new[] { X("chaseCameraRemake", "Remake"), X("chaseCameraOriginal", "Original") },
                () => Settings.OriginalChaseCamera ? 1 : 0, i => Settings.OriginalChaseCamera = i == 1,
                () => X("chaseCameraHelp", "Remake: the camera stays close and keeps the ship centred. Original: it lags behind, the ship swings out in turns.")));
            // Remake: EVERSPACE 2's chase camera in free flight (Flight.Es2ChaseRig); on by default.
            var es2Camera = Toggle("es2FreeFlightCamera", OptionPage.Graphics, () => X("es2FreeFlightCamera", "EVERSPACE 2 camera in free flight"),
                () => Settings.Es2FreeFlightCamera, v => Settings.Es2FreeFlightCamera = v);
            es2Camera.description = () => X("es2FreeFlightCameraHelp", "In free flight the camera follows as in EVERSPACE 2: it turns a moment after the ship and rolls with it, trails behind as you speed up or strafe, and widens while boosting. Off: the chase camera above. Also its close view, free look and camera shakes.");
            list.Add(es2Camera);
            // Remake: the interface's size, width and edge margin (UiLayout, docs/UI-DESIGN.md "Scaling").
            list.Add(Confirmed(Choice("uiScale", OptionPage.Accessibility, () => X("uiScale", "Interface size"), false,
                () => System.Array.ConvertAll(UiScaleSteps, p => p + " %"),
                () => Mathf.Max(0, UiLayout.NearestStep(UiScaleSteps, Settings.UiScalePercent)), i => Settings.UiScalePercent = UiScaleSteps[Mathf.Clamp(i, 0, UiScaleSteps.Length - 1)],
                () => X("uiScaleHelp", "Makes text, buttons and the HUD bigger or smaller. 100 % already suits your screen."))));
            // Remake (docs/UI-DESIGN.md "Accessibility"): the text alone up to 200 % (XAG 101), high contrast, reduced motion,
            // colour-blind markers.
            list.Add(Confirmed(Choice("uiTextScale", OptionPage.Accessibility, () => X("uiTextScale", "Text size"), false,
                () => System.Array.ConvertAll(UiTextSteps, p => p + " %"),
                () => Mathf.Max(0, UiLayout.NearestStep(UiTextSteps, Settings.UiTextScalePercent)), i => Settings.UiTextScalePercent = UiTextSteps[Mathf.Clamp(i, 0, UiTextSteps.Length - 1)],
                () => X("uiTextScaleHelp", "Makes only the text bigger; long texts wrap or scroll."))));
            // Remake (the user's request, 2026-10-24): the interface font (UiFont), Klavika or one the player imported or has
            // installed; the import's and removal's rows under it.
            var uiFont = Choice("uiFont", OptionPage.Accessibility, () => X("uiFont", "Interface font"), false,
                () => UiFont.Choices().ConvertAll(c => c.name ?? string.Format(X("uiFontDefault", "{0} (default)"), UiFont.DefaultName)).ToArray(),
                () => Mathf.Max(0, UiFont.Choices().FindIndex(c => c.key == Settings.UiFont)),
                i => { var all = UiFont.Choices(); Settings.UiFont = all[Mathf.Clamp(i, 0, all.Count - 1)].key; },
                () => UiFont.Current == null && UiFont.Problem != null ? UiFont.Problem
                    : string.Format(X("uiFontHelp", "The font of every menu and the HUD: {0}, a font file you import (Klavika, if you own it), or one installed on this device."), UiFont.DefaultName));
            uiFont.defaultValue = () => 0f;
            list.Add(uiFont);
            list.Add(new OptionDef
            {
                id = "uiFontImport", page = OptionPage.Accessibility, kind = OptionKind.Button,
                label = () => X("uiFontImport", "Import font file…"),
                description = () => UiFont.Problem ?? X("uiFontImportHelp", "Pick a .ttf, .otf or .ttc file; it is copied into the game's Fonts folder and used at once."),
                visible = () => Modding.ModImport.Available,
                action = () => UiFont.Import(X("uiFontImport", "Import font file…"), _ => OptionControl.RefreshShown()),
            });
            list.Add(new OptionDef
            {
                id = "uiFontRemove", page = OptionPage.Accessibility, kind = OptionKind.Button,
                label = () => X("uiFontRemove", "Remove this font file"),
                description = () => X("uiFontRemoveHelp", "Deletes the imported font in use; Inter comes back."),
                visible = () => (Settings.UiFont ?? "").StartsWith(UiFont.FilePrefix, System.StringComparison.Ordinal),
                action = UiFont.RemoveCurrent,
            });
            var highContrast = Toggle("highContrast", OptionPage.Accessibility, () => X("highContrast", "High contrast"),
                () => Settings.HighContrast, v => Settings.HighContrast = v);
            highContrast.description = () => X("highContrastHelp", "Solid panels and brighter secondary text and lines.");
            list.Add(highContrast);
            var reduceMotion = Toggle("reduceMotion", OptionPage.Accessibility, () => X("reduceMotion", "Reduce motion"),
                () => Settings.ReduceMotion, v => Settings.ReduceMotion = v);
            reduceMotion.description = () => X("reduceMotionHelp", "Menus and panels appear at once instead of sliding and fading in.");
            list.Add(reduceMotion);
            var colorblind = Toggle("colorblindMarkers", OptionPage.Accessibility, () => X("colorblindMarkers", "Colour-blind markers"),
                () => Settings.ColorblindMarkers, v => Settings.ColorblindMarkers = v);
            colorblind.description = () => X("colorblindMarkersHelp", "Friendly ships are blue instead of green.");
            list.Add(colorblind);
            // Modified (a player's wish): the animated dialogue's coloured names and their icons, off by default (TextReveal).
            var dialogueHighlights = Toggle("dialogueHighlights", OptionPage.Accessibility, () => X("dialogueHighlights", "Dialogue highlights"),
                () => Settings.DialogueHighlights, v => Settings.DialogueHighlights = v);
            dialogueHighlights.description = () => X("dialogueHighlightsHelp",
                "In animated dialogue, names, places, ships, items and races in colour, with icons before them (credits, race emblems, item icons). Off: plain text.");
            list.Add(dialogueHighlights);
            var steadyMining = Toggle("steadyMining", OptionPage.Accessibility, () => X("steadyMining", "Steady mining drill"),
                () => Settings.SteadyMining, v => Settings.SteadyMining = v);
            steadyMining.description = () => X("steadyMiningHelp", "In the mining minigame the drill holds itself in the centre: no steering needed.");
            list.Add(steadyMining);
            // Remake: the game mouse cursor's size (GameCursor); desktop only, phones have none.
            if (!Application.isMobilePlatform)
            {
                var cursorSize = Choice("cursorSize", OptionPage.Accessibility, () => X("cursorSize", "Cursor size"), false,
                    () => System.Array.ConvertAll(CursorSizeSteps, p => p + " %"),
                    () => Mathf.Max(0, UiLayout.NearestStep(CursorSizeSteps, Settings.CursorSizePercent)),
                    i => Settings.CursorSizePercent = CursorSizeSteps[Mathf.Clamp(i, 0, CursorSizeSteps.Length - 1)],
                    () => X("cursorSizeHelp", "The size of the game mouse cursor (Graphics > Game mouse cursor)."));
                list.Add(cursorSize);
            }
            // Remake (players' wish): the original game's look for every menu, the remake's screens and features kept
            // (Settings.OriginalUi, GoF2Original.uss).
            list.Add(Choice("originalUi", OptionPage.Gameplay, () => X("uiStyle", "Interface style"), true,
                () => new[] { X("uiStyleRemake", "Remake"), X("uiStyleOriginal", "Original") },
                () => Settings.OriginalUi ? 1 : 0, i => Settings.OriginalUi = i == 1,
                () => X("uiStyleHelp", "Both Cosmetic Experience presets use the Remake interface. The Original interface has dated layout and usability and is available as a manual Custom option.")));
            list.Add(Choice("uiWidth", OptionPage.Graphics, () => X("uiWidth", "Interface width"), true,
                () => new[] { "16:9", "21:9", X("uiWidthFull", "Full width") },
                () => Settings.UiWidth, i => Settings.UiWidth = i,
                () => X("uiWidthHelp", "Keeps the HUD and menus in a 16:9 or 21:9 area on wider screens.")));
            list.Add(Choice("uiMargin", OptionPage.Graphics, () => X("uiMargin", "Screen edge margin"), false,
                () => System.Array.ConvertAll(UiMarginSteps, m => m < 0f ? X("uiMarginAuto", "Automatic") : m == 0f ? X("off", "Off") : m.ToString("0.#") + " %"),
                () => Mathf.Max(0, System.Array.IndexOf(UiMarginSteps, Settings.UiMarginPercent)), i => Settings.UiMarginPercent = UiMarginSteps[Mathf.Clamp(i, 0, UiMarginSteps.Length - 1)],
                () => X("uiMarginHelp", "Moves the interface in from the screen's edges, for TVs that cut them off.")));
            // Remake (the user's request): the device's safe area (SafeArea.Device) kept clear, on both sides, or not at all.
            // Phones only (UnityEngine.Device: the Device Simulator too); a desktop's safe area is the whole screen.
            var screenCutout = Choice("screenCutout", OptionPage.Graphics, () => X("screenCutout", "Camera cutout"), true,
                () => new[] { X("screenCutoutClear", "Keep clear"), X("screenCutoutBoth", "Both sides"), X("screenCutoutFull", "Full screen") },
                () => Settings.ScreenCutout, i => Settings.ScreenCutout = i,
                () => X("screenCutoutHelp", "Keep clear moves the interface away from the camera hole or notch. Both sides leaves the same gap on the other side, so the interface stays centred. Full screen uses the whole display: the camera may cover a little of the interface."));
            screenCutout.visible = () => UnityEngine.Device.Application.isMobilePlatform;
            list.Add(screenCutout);
            list.Add(Toggle("showFps", OptionPage.Graphics, () => X("showFps", "Show FPS"), () => Settings.ShowFps, v => Settings.ShowFps = v));
            // Remake (#137): the counter in any corner or the middle of any side, so it can stay clear of what a player watches.
            var fpsPosition = Choice("fpsPosition", OptionPage.Graphics, () => X("fpsPosition", "FPS counter position"), false,
                () => new[]
                {
                    X("fpsPosTopLeft", "Top left"), X("fpsPosTop", "Top"), X("fpsPosTopRight", "Top right"),
                    X("fpsPosLeft", "Left"), X("fpsPosRight", "Right"),
                    X("fpsPosBottomLeft", "Bottom left"), X("fpsPosBottom", "Bottom"), X("fpsPosBottomRight", "Bottom right"),
                },
                () => Settings.FpsPosition, i => Settings.FpsPosition = i,
                () => X("fpsPositionHelp", "Where the FPS counter sits."));
            fpsPosition.enabled = () => Settings.ShowFps;
            // Remake (2026-11-20, the user's request; docs/notes/options.md "Benchmark"): the benchmark run (UI.BenchmarkRunner);
            // main menu only: it flies a throwaway game.
            list.Add(new OptionDef
            {
                id = "benchmark", page = OptionPage.Graphics, kind = OptionKind.Button, menuOnly = true,
                label = () => X("benchmark", "Benchmark") + "…",
                description = () => X("benchmarkHelp", "Flies a set of fixed scenes by itself with the settings in use and shows the frame rates, what limits them and your system, to save or share. About three minutes."),
                action = () => BenchmarkPressed?.Invoke(),
            });
            list.Add(fpsPosition);
            // Remake (2026-11-28, the user's request: "settings for the recording, like resolution, framerate etc."): the
            // built-in screen recorder (ScreenRecorder), Windows and Android; the clips manager shows these rows too.
            if (ScreenRecorder.Supported)
            {
                list.Add(Choice("recordResolution", OptionPage.Graphics, () => X("recordResolution", "Recording resolution"), false,
                    () => System.Array.ConvertAll(Settings.RecordHeights, h => h == 0 ? X("recordScreen", "Screen") : h + "p"),
                    () => Settings.RecordResolution, i => Settings.RecordResolution = i,
                    () => X("recordResolutionHelp", "The clips' height; never more than the screen's. Higher is sharper and makes bigger files.")));
                list.Add(Choice("recordAspect", OptionPage.Graphics, () => X("recordAspect", "Recording aspect ratio"), false,
                    () => System.Array.ConvertAll(Settings.RecordAspectNames, n => n.Length == 0 ? X("recordScreen", "Screen") : n),
                    () => Settings.RecordAspect, i => Settings.RecordAspect = i,
                    () => X("recordAspectHelp", "The clips' shape. Screen records all of it; another shape records the middle of the screen in that shape, such as 21:9 for a film look or 9:16 for a phone held upright.")));
                list.Add(Choice("recordFrameRate", OptionPage.Graphics, () => X("recordFrameRate", "Recording frame rate"), true,
                    () => System.Array.ConvertAll(Settings.RecordFrameRates, f => f + " fps"),
                    () => Settings.RecordFrameRate, i => Settings.RecordFrameRate = i,
                    () => X("recordFrameRateHelp", "24 looks like film, 60 is the smoothest. A game running slower than this repeats frames.")));
                list.Add(Choice("recordQuality", OptionPage.Graphics, () => X("recordQuality", "Recording quality"), false,
                    () => new[] { X("recordQualityLow", "Low"), X("recordQualityMedium", "Medium"), X("recordQualityHigh", "High"), X("recordQualityVeryHigh", "Very high") },
                    () => Settings.RecordQuality, i => Settings.RecordQuality = i,
                    () => X("recordQualityHelp", "How much detail the video keeps in fast action; higher makes bigger files.")));
                var recordSound = Toggle("recordSound", OptionPage.Graphics, () => X("recordSound", "Record game sound"), () => Settings.RecordSound, v => Settings.RecordSound = v);
                recordSound.description = () => X("recordSoundHelp", "The game's sound, music and voices in the clip (not the microphone).");
                list.Add(recordSound);
                var recordInterface = Toggle("recordInterface", OptionPage.Graphics, () => X("recordInterface", "Record the interface"), () => Settings.RecordInterface, v => Settings.RecordInterface = v);
                recordInterface.description = () => X("recordInterfaceHelp", "The HUD, menus, subtitles and screen effects in the clip. Off: the 3D picture only.");
                list.Add(recordInterface);
                list.Add(Choice("recordIndicator", OptionPage.Graphics, () => X("recordIndicator", "Recording indicator"), true,
                    () => new[] { X("off", "Off"), X("recordIndicatorStart", "First seconds"), X("recordIndicatorAlways", "Always") },
                    () => Settings.RecordIndicator, i => Settings.RecordIndicator = i,
                    () => X("recordIndicatorHelp", "The red mark at the top right while recording. It is never in the video.")));
                list.Add(new OptionDef
                {
                    id = "recordedClips", page = OptionPage.Graphics, kind = OptionKind.Button,
                    label = () => X("recordedClips", "Recorded clips") + "…",
                    description = () => X("recordedClipsHelp", "Play, share, rename or delete what you recorded."),
                    action = ScreenRecorder.ShowClips,
                });
            }
            // Modified: the interface's own mouse cursor (GameCursor); desktop only, phones have none.
            if (!Application.isMobilePlatform)
            {
                var gameCursor = Toggle("gameCursor", OptionPage.Graphics, () => X("gameCursor", "Game mouse cursor"), () => Settings.GameCursor, v => Settings.GameCursor = v);
                gameCursor.description = () => X("gameCursorHelp", "A mouse cursor in the interface's style; off, the system's.");
                list.Add(gameCursor);
            }
        }
    }
}

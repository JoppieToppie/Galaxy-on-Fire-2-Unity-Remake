// Settings.cs
// Player options (original: Globals::init option defaults / the options menu: music, sound and voice volume,
// brightness, quality, steering sensitivity, invert, Reference/research/mainmenu_notes.md 2.6), stored in PlayerPrefs.
// Plain C# so menus and game code can share it; Bootstrap applies the process-wide ones. The rest are remake options.

using System;
using System.Collections.Generic;
using UnityEngine;

using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    /// <summary>Frame rate option (remake only; the original ran at the device's fixed rate).
    /// The first five are stored by their number since the option exists; the limits added later (2026-11-20, the user's
    /// "add more FrameRate limit options") follow them, and Settings.FrameRateChoices has the order the option shows.</summary>
    public enum FrameRate
    {
        Fps30, Fps60, Fps120, Uncapped, VSync,
        Fps40, Fps45, Fps50, Fps72, Fps75, Fps90, Fps100, Fps144, Fps165, Fps180, Fps200, Fps240, Fps300, Fps360,
    }

    /// <summary>Window mode option (desktop only).</summary>
    public enum DisplayMode { Borderless, Fullscreen, Windowed }

    /// <summary>Settings.FlightStyle's values.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class FlightStyles
    {
        public const int Original = 0, Free = 1, Chorus = 2;
        public const int Count = 3;

        /// <summary>A free-flight style: no throttle, the keys held (Free after EVERSPACE 2, Chorus after Chorus; both fly
        /// through FlightModel.StepFree and share free flight's tuning, mods' "free" bonuses included).</summary>
        public static bool IsFree(int style) => style == Free || style == Chorus;

        /// <summary>The style the game flies with now: what a mod or an event sets (Modding.ModFlight: an event, the ship
        /// flown, the mod campaign, a new-game option), else the player's option (Settings.FlightStyle).</summary>
        public static int Current { get { int f = Modding.ModFlight.ForcedStyle; return f >= 0 ? f : Settings.FlightStyle; } }

        /// <summary>A mod or an event decides the style (the option's choice doesn't apply now).</summary>
        public static bool Forced => Modding.ModFlight.ForcedStyle >= 0;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Settings
    {
        const string Prefix = "gof2.";

        /// <summary>The original's vertical field of view (MGame::reset, 1.22 rad).</summary>
        public const float OriginalFov = 1.22f * Mathf.Rad2Deg;
        public const float DefaultDeadzone = 0.125f;   // the Input System's default stick dead zone

        public static event Action Changed;

        // ---- sound -------------------------------------------------------------------------------------------

        public static float MasterVolume { get => Get("masterVolume", 1f); set => Set("masterVolume", Mathf.Clamp01(value)); }
        public static float MusicVolume { get => Get("musicVolume", 0.8f); set => Set("musicVolume", Mathf.Clamp01(value)); }
        public static float SfxVolume { get => Get("sfxVolume", 1f); set => Set("sfxVolume", Mathf.Clamp01(value)); }
        public static float VoiceVolume { get => Get("voiceVolume", 1f); set => Set("voiceVolume", Mathf.Clamp01(value)); }

        // ---- graphics ----------------------------------------------------------------------------------------

        public static DisplayMode DisplayMode
        {
            get => (DisplayMode)Mathf.Clamp(Mathf.RoundToInt(Get("displayMode", 0f)), 0, (int)DisplayMode.Windowed);
            set => Set("displayMode", (float)value);
        }

        /// <summary>Screen resolution (desktop); 0 x 0 = the display's own.</summary>
        public static Vector2Int Resolution
        {
            get => new Vector2Int(Mathf.RoundToInt(Get("resolutionWidth", 0f)), Mathf.RoundToInt(Get("resolutionHeight", 0f)));
            set { SetQuiet("resolutionWidth", value.x); Set("resolutionHeight", value.y, force: true); }
        }

        /// <summary>Frame rate limit, applied by Bootstrap. V-Sync (display refresh rate) by default; 60 on Android (the user's
        /// choice, 2026-10-22: a 120 Hz phone rendering at 120 heats up and throttles) and on iOS (2026-11-14, the user's
        /// "optimize the game for the iPhone Duo": its two ProMotion screens are 120 Hz).</summary>
        public static FrameRate FrameRate
        {
            get => (FrameRate)Mathf.Clamp(Mathf.RoundToInt(Get("frameRate", (float)(AndroidDefaults || IosDefaults ? FrameRate.Fps60 : FrameRate.VSync))), 0, (int)FrameRate.Fps360);
            set => Set("frameRate", (float)value);
        }

        /// <summary>The frame rate option's choices in the order it shows them: the limits from low to high, then
        /// Uncapped and V-Sync.</summary>
        public static readonly FrameRate[] FrameRateChoices =
        {
            FrameRate.Fps30, FrameRate.Fps40, FrameRate.Fps45, FrameRate.Fps50, FrameRate.Fps60, FrameRate.Fps72, FrameRate.Fps75,
            FrameRate.Fps90, FrameRate.Fps100, FrameRate.Fps120, FrameRate.Fps144, FrameRate.Fps165, FrameRate.Fps180, FrameRate.Fps200,
            FrameRate.Fps240, FrameRate.Fps300, FrameRate.Fps360, FrameRate.Uncapped, FrameRate.VSync,
        };

        /// <summary>A frame rate choice's limit in frames a second; 0 for Uncapped and V-Sync.</summary>
        public static int FrameRateLimit(FrameRate rate) => rate switch
        {
            FrameRate.Fps30 => 30, FrameRate.Fps40 => 40, FrameRate.Fps45 => 45, FrameRate.Fps50 => 50, FrameRate.Fps60 => 60,
            FrameRate.Fps72 => 72, FrameRate.Fps75 => 75, FrameRate.Fps90 => 90, FrameRate.Fps100 => 100, FrameRate.Fps120 => 120,
            FrameRate.Fps144 => 144, FrameRate.Fps165 => 165, FrameRate.Fps180 => 180, FrameRate.Fps200 => 200, FrameRate.Fps240 => 240,
            FrameRate.Fps300 => 300, FrameRate.Fps360 => 360,
            _ => 0,
        };

        /// <summary>URP render scale; 0 = the platform's render pipeline asset (1 on PC, 0.8 on mobile).</summary>
        public static float RenderScale { get => Get("renderScale", Default("renderScale", 0f)); set => Set("renderScale", value <= 0f ? 0f : Mathf.Clamp(value, 0.5f, 2f)); }

        /// <summary>Upscaler: 0 off (URP's automatic bilinear / point), 1 AMD FSR 1 (sharpening, also at 100 %), 2 Unity STP
        /// (temporal: anti-aliasing and upscaling, replaces MSAA), 3 NVIDIA DLSS and 4 AMD FSR 2 / 3 / 4 (temporal, the render
        /// resolution by UpscalerQuality; desktop builds with the upscaler framework only, UpscalerFramework), 5 Apple MetalFX
        /// Spatial and 6 MetalFX Temporal (macOS / iOS on Metal, from the render scale; 6 temporal like STP), 7 Intel XeSS
        /// (2026-11-20: temporal like DLSS, on any recent GPU; Windows Direct3D 12 builds with its plugin, XessUpscaler).</summary>
        public static int Upscaler { get => Mathf.RoundToInt(Get("upscaler", Default("upscaler", 0f))); set => Set("upscaler", Mathf.Clamp(value, 0, 7)); }
        public const int UpscalerOff = 0, UpscalerFsr = 1, UpscalerStp = 2, UpscalerDlss = 3, UpscalerFsrTemporal = 4,
            UpscalerMetalFxSpatial = 5, UpscalerMetalFxTemporal = 6, UpscalerXess = 7;

        /// <summary>DLSS / FSR 2+ quality mode (UpscalerFramework.Quality*): 0 native (DLAA / native AA), 1 quality (default),
        /// 2 balanced, 3 performance, 4 ultra performance.</summary>
        public static int UpscalerQuality { get => Mathf.RoundToInt(Get("upscalerQuality", 1f)); set => Set("upscalerQuality", Mathf.Clamp(value, 0, 4)); }

        // Remake (2026-11-20, the user's request): HDR display output (desktop; Bootstrap.ApplyHdr, docs/notes/options.md
        // "HDR"): off by default. The rest are URP's HDR tonemapping parameters (its Tonemapping override).
        public static bool Hdr { get => GetBool("hdr", false); set => SetBool("hdr", value); }
        /// <summary>The brightness of white (the interface, a white wall) in nits.</summary>
        public static float HdrPaperWhite { get => Get("hdrPaperWhite", 200f); set => Set("hdrPaperWhite", Mathf.Clamp(value, 80f, 400f)); }
        /// <summary>The display's own brightness limits (what it reports) in place of HdrPeak / HdrBlack.</summary>
        public static bool HdrDetectLimits { get => GetBool("hdrDetectLimits", true); set => SetBool("hdrDetectLimits", value); }
        public static float HdrPeak { get => Get("hdrPeak", 1000f); set => Set("hdrPeak", Mathf.Clamp(value, 400f, 4000f)); }
        public static float HdrBlack { get => Get("hdrBlack", 0.005f); set => Set("hdrBlack", Mathf.Clamp(value, 0f, 0.5f)); }
        /// <summary>0 none (the picture as the game makes it, its highlights past white), 1 Neutral (default), 2 ACES.</summary>
        public static int HdrTonemapping { get => Mathf.RoundToInt(Get("hdrTonemapping", 1f)); set => Set("hdrTonemapping", Mathf.Clamp(value, 0, 2)); }
        /// <summary>ACES: the display preset, 0 1000 nits, 1 2000, 2 4000.</summary>
        public static int HdrAcesPreset { get => Mathf.RoundToInt(Get("hdrAcesPreset", 0f)); set => Set("hdrAcesPreset", Mathf.Clamp(value, 0, 2)); }
        /// <summary>Neutral: how the range is reduced to the display's, 0 BT.2390 (default), 1 Reinhard; and how far bright
        /// colours may shift in hue toward white (0 keeps the hue).</summary>
        public static int HdrRangeReduction { get => Mathf.RoundToInt(Get("hdrRangeReduction", 0f)); set => Set("hdrRangeReduction", Mathf.Clamp(value, 0, 1)); }
        public static float HdrHueShift { get => Get("hdrHueShift", 0f); set => Set("hdrHueShift", Mathf.Clamp01(value)); }

        /// <summary>Remake (2026-11-20, the user's request): the DLSS model ("render preset") in place of NVIDIA's pick for the
        /// quality mode: 0 default, else the NVIDIA module's DLSSPreset value (a bit: F, J, K, L, M ...; a preset the
        /// quality mode doesn't offer falls back to the default, UpscalerFramework.DlssPresets).</summary>
        public static int DlssPreset { get => Mathf.RoundToInt(Get("dlssPreset", 0f)); set => Set("dlssPreset", Mathf.Max(0, value)); }

        /// <summary>FSR 4 Lite (remake, 2026-11-16, the user's request): AMD's smaller FSR 4 model in place of the GPU's own,
        /// where FSR 4 runs through ffx-vk-linux (Linux; docs/notes/options.md "FSR on Linux"). Off by default.</summary>
        public static bool Fsr4Lite { get => GetBool("fsr4Lite", false); set => SetBool("fsr4Lite", value); }

        /// <summary>Remake (2026-11-20, the user's request): NVIDIA DLSS Frame Generation, the frames made between two
        /// rendered ones: 0 off (default), 1..5 that many generated frames per rendered one (2x .. 6x; what the GPU runs,
        /// FrameGeneration.MaxFrames), 6 dynamic (the driver picks the multiplier for the display's refresh rate, where
        /// it can). Windows D3D12 players on RTX cards with Streamline's DLLs in the build; Streamline is started at the
        /// next start of the game (docs/notes/options.md "Frame generation").</summary>
        public static int FrameGeneration { get => Mathf.RoundToInt(Get("frameGeneration", 0f)); set => Set("frameGeneration", Mathf.Clamp(value, 0, FrameGenerationDynamic)); }
        public const int FrameGenerationDynamic = 6;
        /// <summary>Remake (2026-11-20): who makes the generated frames where both can: 0 NVIDIA DLSS (default), 1 AMD FSR
        /// (FrameGeneration.UsesFsr; a start's choice, like turning frame generation on).</summary>
        public static int FrameGenerationProvider { get => Mathf.RoundToInt(Get("frameGenerationProvider", 0f)); set => Set("frameGenerationProvider", Mathf.Clamp(value, 0, 1)); }
        public const int FrameGenerationDlss = 0, FrameGenerationFsr = 1;

        /// <summary>Dynamic frame generation's target frame rate: 0 the display's refresh rate (default), else frames a second.</summary>
        public static int FrameGenerationTarget { get => Mathf.RoundToInt(Get("frameGenerationTarget", 0f)); set => Set("frameGenerationTarget", Mathf.Clamp(value, 0, 1000)); }

        /// <summary>Remake (2026-11-20, the user's request): DLSS neural rendering ("DLSS 5") on the finished picture, where
        /// the GPU runs it (RTX 50 and up, by NVIDIA's own check) and its two DLLs are beside the plugin: off by default; its
        /// intensity 0..1 (docs/notes/options.md "Neural rendering").</summary>
        public static bool NeuralRendering { get => GetBool("neuralRendering", false); set => SetBool("neuralRendering", value); }
        public static float NeuralRenderingIntensity { get => Get("neuralRenderingIntensity", 1f); set => Set("neuralRenderingIntensity", Mathf.Clamp01(value)); }
        /// <summary>DLSS-NR's other strengths (0..1, the plugin's defaults 1): how far it changes the lighting's tones, the
        /// fine structure, and the structure of skin; and its quality mode (0 performance, 1 balanced, 2 quality: default).</summary>
        public static float NeuralRenderingTone { get => Get("neuralRenderingTone", 1f); set => Set("neuralRenderingTone", Mathf.Clamp01(value)); }
        public static float NeuralRenderingStructure { get => Get("neuralRenderingStructure", 1f); set => Set("neuralRenderingStructure", Mathf.Clamp01(value)); }
        public static float NeuralRenderingSkin { get => Get("neuralRenderingSkin", 1f); set => Set("neuralRenderingSkin", Mathf.Clamp01(value)); }
        public static int NeuralRenderingQuality { get => Mathf.RoundToInt(Get("neuralRenderingQuality", 2f)); set => Set("neuralRenderingQuality", Mathf.Clamp(value, 0, 2)); }

        /// <summary>Remake (2026-11-20): NVIDIA Reflex Low Latency through the same Streamline: 0 off (default), 1 on,
        /// 2 on + boost. Frame generation runs with at least "on" (DLSS-G needs it).</summary>
        public static int Reflex { get => Mathf.RoundToInt(Get("reflex", 0f)); set => Set("reflex", Mathf.Clamp(value, 0, 2)); }

        /// <summary>Remake (2026-11-20): NVIDIA Image Scaling's sharpening of the finished picture (Streamline's sl.nis,
        /// PictureFiltersPass): 0 off (default) .. 1.</summary>
        public static float NisSharpness { get => Get("nisSharpness", 0f); set => Set("nisSharpness", Mathf.Clamp01(value)); }
        /// <summary>Remake (#334): AMD's Contrast Adaptive Sharpening on every GPU (Visuals.SharpenPass), 0 = off.</summary>
        public static float Sharpening { get => Get("sharpening", 0f); set => Set("sharpening", Mathf.Clamp01(value)); }
        /// <summary>Remake (#386): the player's muzzle flashes light the hull and what is near (Flight.GunRig), off by default.</summary>
        public static bool MuzzleLights { get => GetBool("muzzleLights", false); set => SetBool("muzzleLights", value); }

        /// <summary>Remake (2026-11-20): RTX Dynamic Vibrance (Streamline's sl.deepdvc: AI-driven colour vibrance on the
        /// finished picture), off by default, with NVIDIA's defaults for its two strengths.</summary>
        public static bool DynamicVibrance { get => GetBool("dynamicVibrance", false); set => SetBool("dynamicVibrance", value); }
        public static float DynamicVibranceIntensity { get => Get("dynamicVibranceIntensity", 0.5f); set => Set("dynamicVibranceIntensity", Mathf.Clamp01(value)); }
        public static float DynamicVibranceSaturation { get => Get("dynamicVibranceSaturation", 0.25f); set => Set("dynamicVibranceSaturation", Mathf.Clamp01(value)); }

        /// <summary>Remake (2026-11-20): AMD Anti-Lag 2 (the driver's low-latency pacing, Radeon cards under D3D12; the
        /// plugin's Gof2Sl_AntiLag). Off by default; changes at once.</summary>
        public static bool AntiLag { get => GetBool("antiLag", false); set => SetBool("antiLag", value); }

        /// <summary>MSAA samples (1 = off, 2, 4, 8); 0 = the platform's render pipeline asset.</summary>
        public static int Msaa { get => Mathf.RoundToInt(Get("msaa", Default("msaa", 0f))); set => Set("msaa", value); }

        /// <summary>Remake: the anti-aliasing of the finished image on the cameras that draw the game (Visuals.
        /// ScreenAntialiasing), on top of MSAA (the models' edges only): 0 SMAA (the scenes' cameras as built; the station
        /// camera takes URP's TAA where it can), 1 FXAA (cheaper, a little softer; the Low preset), 2 TAA (URP's temporal AA
        /// on every camera; needs MSAA off and no temporal upscaler, else SMAA), 3 off.</summary>
        public static int PostAntialiasing { get => Mathf.Clamp(Mathf.RoundToInt(Get("postAa", Default("postAa", PostAaSmaa))), 0, 3); set => Set("postAa", Mathf.Clamp(value, 0, 3)); }
        public const int PostAaSmaa = 0, PostAaFxaa = 1, PostAaTaa = 2, PostAaOff = 3;

        // The original's "Quality" option (504; texts 507-512: Low = smoke off, fog off, detail low; Medium = smoke off, fog
        // off, detail medium; High = everything on, the default, Globals::init options+0x28 = 1.0) split into its parts
        // (remake, the user's request 2026-10-23: it doubled the Graphics preset). A player who had set it keeps what it meant
        // (OldQuality) until they set the new options.

        /// <summary>Remake: the fire and smoke effects (ShipSmoke, ShipBurn, WreckBurn): damaged ships' smoke, the death burn,
        /// burning wrecks. The original's Quality Low / Medium turned them off.</summary>
        public static bool FireSmoke { get => GetBool("fireSmoke", OldQuality("fireSmoke", 1f) > 0.5f); set => SetBool("fireSmoke", value); }

        /// <summary>Remake: the fog of the systems that have it (Bootstrap.SetSceneFog). Off in the original's Quality Low / Medium.</summary>
        public static bool Fog { get => GetBool("fog", OldQuality("fog", 1f) > 0.5f); set => SetBool("fog", value); }

        /// <summary>Remake: how far the levels of detail switch (QualitySettings.lodBias x 0.35 / 0.6 / 1 / 2 for 0 Low,
        /// 1 Medium, 2 High, 3 Ultra; the original's Quality Low / Medium / High were the first three).</summary>
        public static int DetailDistance { get => Mathf.Clamp(Mathf.RoundToInt(Get("detailDistance", OldQuality("detailDistance", 2f))), 0, 3); set => Set("detailDistance", Mathf.Clamp(value, 0, 3)); }
        public static float DetailDistanceFactor => DetailDistance switch { 0 => 0.35f, 1 => 0.6f, 3 => 2f, _ => 1f };

        /// <summary>Remake: texture filtering (QualitySettings.anisotropicFiltering, Bootstrap): 0 bilinear (Disable),
        /// 1 anisotropic where a texture asks for it (Enable, the phones' quality level), 2 forced on every texture
        /// (ForceEnable, the desktop's quality level), 3 forced at 16x.</summary>
        public static int TextureFiltering { get => Mathf.Clamp(Mathf.RoundToInt(Get("textureFiltering", Default("textureFiltering", 2f))), 0, 3); set => Set("textureFiltering", Mathf.Clamp(value, 0, 3)); }

        /// <summary>A part of the original's Quality while the player had set it and not the new option: High 2 = every part
        /// on and detail High, Medium 1 / Low 0 = effects off and that detail. Else the option's default.</summary>
        static float OldQuality(string key, float other)
        {
            if (defaultReads < 0 && PlayerPrefs.HasKey(Prefix + "quality"))
            {
                int q = Mathf.Clamp(Mathf.RoundToInt(PlayerPrefs.GetFloat(Prefix + "quality", 2f)), 0, 2);
                return key == "detailDistance" ? q : q >= 2 ? 1f : 0f;
            }
            return Default(key, other);
        }

        /// <summary>Remake: Texture quality, the mipmap levels skipped when textures are loaded (QualitySettings.
        /// globalTextureMipmapLimit, Bootstrap): 0 full, 1 half (a quarter of the memory), 2 quarter. The space skies,
        /// reflection cubemaps and HUD images keep theirs (AssetImport.KeepsFullMips: ignoreMipmapLimit); textures made at
        /// run time (the mods') aren't affected. Half in the Low preset.</summary>
        public static int TextureQuality { get => Mathf.Clamp(Mathf.RoundToInt(Get("textureQuality", Default("textureQuality", 0f))), 0, 2); set => Set("textureQuality", Mathf.Clamp(value, 0, 2)); }

        /// <summary>Original "Brightness" option: 0 Dark, 1 Medium, 2 Bright (texts 513-515).</summary>
        public static int Brightness { get => Mathf.RoundToInt(Get("brightness", 1f)); set => Set("brightness", Mathf.Clamp(value, 0, 2)); }

        /// <summary>Exposure offset for the brightness option (applied through post-processing).</summary>
        public static float BrightnessExposure => (Brightness - 1) * 0.35f;

        /// <summary>Post-processing bloom on/off.</summary>
        /// <summary>Bloom: 0 off, 1 the remake's (URP Bloom on the HDR glow of lights, engines and effects), 2 the
        /// original's (ClassicBloomPass: every bright pixel, a soft 256 x 256 glow), 3 both (#45: the remake's glow on the
        /// lights with the original's on the sky, the stars and the planets). Old saves: the "bloom" toggle.</summary>
        public static int BloomStyle
        {
            get => Mathf.RoundToInt(Get("bloomStyle", GetBool("bloom", Default("bloomStyle", BloomRemake) != BloomOff) ? BloomRemake : BloomOff));
            set => Set("bloomStyle", value);
        }
        public const int BloomOff = 0, BloomRemake = 1, BloomOriginal = 2, BloomBoth = 3;

        /// <summary>URP's Bloom on the global volumes (the "Remake" bloom).</summary>
        public static bool Bloom => BloomStyle == BloomRemake || BloomStyle == BloomBoth;
        /// <summary>The original's bloom (ClassicBloomPass), alone or with the remake's.</summary>
        public static bool ClassicBloom => BloomStyle == BloomOriginal || BloomStyle == BloomBoth;
        /// <summary>Remake (a player's wish, 2026-10-18): the remake bloom's strength, a factor 0.25..2 on each scene
        /// volume's own intensity (Bootstrap.ApplyPostProcessing). The original's bloom is the original's: not scaled.</summary>
        public static float BloomStrength { get => Mathf.Clamp(Get("bloomStrength", 1f), 0.25f, 2f); set => Set("bloomStrength", Mathf.Clamp(value, 0.25f, 2f)); }

        /// <summary>The sun's lens flare in flight (LensFlareView).</summary>
        public static bool LensFlare { get => GetBool("lensFlare", Default("lensFlare", 1f) > 0.5f); set => SetBool("lensFlare", value); }

        /// <summary>Remake: a mod sky's live shader where it has one (systems.json skybox "chorus": Chorus's sky drawn as its
        /// game draws it, OrbitBuilder.SetChorusSky), else its baked panorama ("nebula"); from the next orbit. On from Medium up.
        /// Unset, it follows the detail distance (off at Low's), so a desktop player on Low still matches the Low preset.</summary>
        public static bool LiveSkies
        {
            // (unset: worked out on each read, not cached, as the detail distance can change after it)
            get => defaultReads < 0 && PlayerPrefs.HasKey(Prefix + "liveSkies") ? GetBool("liveSkies", true) : Default("liveSkies", DetailDistance > 0 ? 1f : 0f) > 0.5f;
            set => SetBool("liveSkies", value);
        }

        /// <summary>Remake (2026-11-14, the user: "4 options. chorus enhanced on its own which is only a slight improvement whereas
        /// es2 is es2 styled then chorus and es2 combined should be the best of both worlds"): how the game's own skies are drawn
        /// (OrbitBuilder.MakeSky, World.GoF2SkyLayers). Original; Enhanced (Chorus's way: the point stars sharp at any
        /// resolution, the nebulae upscaled by Real-ESRGAN's anime model, the brightest part again as a sharper image patch);
        /// EVERSPACE 2 style (rebuilt from tinted greyscale masks where the nebulae are, clustered stars, a band along their
        /// plane, brighter toward the sun; no painted nebula); Combined (Enhanced with the EVERSPACE 2 layers over it). The
        /// layers need "Live mod skies" (Low: Enhanced's stars and nebulae only). Original by default: the rest invent detail
        /// the original art doesn't have. From the next orbit.</summary>
        public static int SkyStyle { get => Mathf.Clamp(Mathf.RoundToInt(Get("skyStyle", 0f)), 0, 3); set => Set("skyStyle", Mathf.Clamp(value, 0, 3)); }
        public const int SkyOriginal = 0, SkyEnhanced = 1, SkyEs2 = 2, SkyCombined = 3;
        /// <summary>Enhanced and Combined: GoF2SkyHd's upscaled layers and sharp stars (OrbitBuilder.Enhance).</summary>
        public static bool EnhancedSkies => SkyStyle == SkyEnhanced || SkyStyle == SkyCombined;

        /// <summary>Remake (2026-11-14, the user: EVERSPACE 2's sky methods in the base game): clouds of gas round the orbit in its
        /// sky's colours, flown through with parallax (World.NebulaClouds, as ES2's local nebulae). Off by default: the original
        /// has none. From the next orbit.</summary>
        public static bool NebulaClouds { get => GetBool("nebulaClouds", false); set => SetBool("nebulaClouds", value); }

        /// <summary>Remake: the hangar ships' contact shadows (HangarShipShadow): 0 off, 1 only the player's own ship, 2 every
        /// ship (default). Off also drops the station camera's depth texture they read.</summary>
        public static int HangarShadows { get => Mathf.Clamp(Mathf.RoundToInt(Get("hangarShadows", Default("hangarShadows", HangarShadowsPlayer))), 0, 2); set => Set("hangarShadows", Mathf.Clamp(value, 0, 2)); }
        public const int HangarShadowsOff = 0, HangarShadowsPlayer = 1, HangarShadowsAll = 2;
        /// <summary>Remake (the user's request, 2026-11-05): the hangars' service robots (the Terran and Nivelian hangars' bots,
        /// TerranHangarBots). Off: none fly. On by default (StationLevel.ApplyRobotOptions, live while docked).</summary>
        public static bool HangarRobots { get => GetBool("hangarRobots", true); set => SetBool("hangarRobots", value); }
        /// <summary>Remake (2026-11-05): the bars' robots (the Terran bar's bot, the Vossk bar's bartender arms, VosskBarBots).
        /// Off: hidden. On by default.</summary>
        public static bool BarRobots { get => GetBool("barRobots", true); set => SetBool("barRobots", value); }
        /// <summary>Remake: levels of detail (AutoLods): far objects drawn with fewer triangles, the original's LOD meshes
        /// and the ones made from the models (the game's prebaked, the mods' at run time). Off: every model at full detail
        /// (LOD 0, as the original binary's AEGeometry::updateLod). On by default on every platform (the user's choice,
        /// 2026-10-22; it was phones only).</summary>
        public static bool Lods { get => GetBool("lods", Default("lods", 1f) > 0.5f); set => SetBool("lods", value); }
        /// <summary>Remake (the user's request 2026-11-06): the planets drawn as lit 3D spheres rebuilt from their pngs
        /// (World.RebuiltPlanets) in orbit, on the star map and between the systems; off: the original's flat images. Off by
        /// default (2026-11-19: every remake look starts off; the Cosmetic and Remake experiences turn it on); from the next
        /// orbit or star map view.</summary>
        public static bool RebuiltPlanets { get => GetBool("rebuiltPlanets", false); set => SetBool("rebuiltPlanets", value); }
        /// <summary>Remake (docs/notes/player-assets.md "HD resources"): the HD folder's files are read before the copy's
        /// (GameContent.HdActive reads this key itself, "gof2.hdResources": from the next start); on by default.</summary>
        public static bool HdResources { get => GetBool("hdResources", true); set => SetBool("hdResources", value); }
        /// <summary>Remake: the hangar view's depth of field on the player's ship (StationLevel); off by default on phones.</summary>
        public static bool HangarDepthOfField { get => GetBool("hangarDof", Default("hangarDof", 0f) > 0.5f); set => SetBool("hangarDof", value); }   // off by default (2026-10)

        /// <summary>Remake: NPC ships fly with the player's engine system (the *_engine_glow_add mesh and the exhaust
        /// particles) instead of the original's *_engine_add mesh; from the next spawn. Off on Android (the Low preset): a
        /// particle system per NPC ship and the additive glow's overdraw.</summary>
        public static bool NpcPlayerEngines { get => GetBool("npcPlayerEngines", Default("npcPlayerEngines", 1f) > 0.5f); set => SetBool("npcPlayerEngines", value); }

        // ---- graphics presets (remake, the user's request 2026-10-22) -----------------------------------------------

        /// <summary>Options > Graphics "Graphics preset": Low, Medium, High and Ultra set these options at once (ApplyPreset);
        /// the row shows the preset the options match, else Custom (OptionsCatalog). High is the desktop's defaults, so a fresh
        /// install there shows High; Low is Android's defaults (AndroidDefaults: every key here a player never set), for
        /// lower-end phones' frame rate and heat; Ultra (the user's request 2026-10-23) every option at its most. The frame
        /// rate isn't part of them (Android's default is 60 on its own).</summary>
        public const int PresetLow = 0, PresetMedium = 1, PresetHigh = 2, PresetUltra = 3, PresetCustom = 4;

        public static readonly string[] PresetKeys =
        {
            "renderScale", "upscaler", "msaa", "postAa", "bloomStyle", "hangarShadows", "hangarDof", "lensFlare", "npcPlayerEngines", "lods",
            "textureQuality", "fireSmoke", "fog", "detailDistance", "textureFiltering", "liveSkies",
        };

        // One row per preset, in PresetKeys' order. Low / Medium as the original's Quality Low / Medium (fire, smoke and fog
        // off, detail distance x0.35 / x0.6); render scale with FSR 1 sharpening it back up (only where the device runs FSR,
        // Bootstrap.ActiveUpscaler); MSAA 1 = off (the cameras' post anti-aliasing stays: FXAA on Low, the cheapest, else
        // SMAA); bloom off on Low (both blooms are full-screen passes). Ultra: 150 % render scale (200 % is in the row, but
        // four times the pixels of 100 % with MSAA 8x is past most GPUs), MSAA 8x, every hangar ship's shadow, depth of
        // field, no made levels of detail, detail distance x2, 16x filtering.
        static readonly float[][] Presets =
        {
            //      scale  upscaler     msaa post aa     bloom        hangar shadows       dof lens npcEng lods textures fire fog detail filter skies
            new[] { 0.67f, UpscalerFsr, 1f, PostAaFxaa, BloomOff,    HangarShadowsOff,    0f, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 1f, 0f },
            new[] { 0.8f,  UpscalerFsr, 1f, PostAaSmaa, BloomRemake, HangarShadowsPlayer, 0f, 1f, 0f, 1f, 0f, 0f, 0f, 1f, 1f, 1f },
            new[] { 1f,    UpscalerOff, 1f, PostAaSmaa, BloomRemake, HangarShadowsPlayer, 0f, 1f, 1f, 1f, 0f, 1f, 1f, 2f, 2f, 1f },
            new[] { 1.5f,  UpscalerOff, 8f, PostAaSmaa, BloomRemake, HangarShadowsAll,    1f, 1f, 1f, 0f, 0f, 1f, 1f, 3f, 3f, 1f },
        };

        /// <summary>'key''s value in 'preset' (PresetLow..PresetUltra). On Apple's devices (AppleUpscaler) the presets' FSR 1
        /// is MetalFX Spatial, Apple's own spatial upscaler, like for like (2026-11-14, the user: "why fsr when metalfx is a
        /// thing"; not Temporal: the temporal paths ghost on fast flight, and neither is yet seen on a device).</summary>
        public static float PresetValue(int preset, string key)
        {
            float v = Presets[Mathf.Clamp(preset, 0, Presets.Length - 1)][Array.IndexOf(PresetKeys, key)];
            if (key == "upscaler" && Mathf.Approximately(v, UpscalerFsr) && AppleUpscaler) return UpscalerMetalFxSpatial;
            // iOS's Medium (its default): FXAA, one pass, for SMAA's three; MetalFX takes the edges on again as it upscales,
            // and the phones' screens are 430 - 460 ppi (2026-11-14, the user's "what can we do to improve performance for ios")
            if (key == "postAa" && preset == PresetMedium && IosDefaults) return PostAaFxaa;
            return v;
        }

        /// <summary>The presets take MetalFX in FSR 1's place: iOS (IosDefaults, its tests' override too) and macOS players.</summary>
        public static bool AppleUpscaler => IosDefaults || Application.platform == RuntimePlatform.OSXPlayer;

        /// <summary>Sets every option of 'preset' (PresetLow..PresetUltra; anything else does nothing), one Changed.</summary>
        public static void ApplyPreset(int preset)
        {
            if (preset < 0 || preset >= Presets.Length) return;
            for (int i = 0; i < PresetKeys.Length; i++) SetQuiet(PresetKeys[i], PresetValue(preset, PresetKeys[i]));   // (Apple's MetalFX swap too)
            PlayerPrefs.Save();
            RaiseChanged();
        }

        /// <summary>The Android defaults: the Low preset and 60 fps (the user's choice, 2026-10-22). Tests set the override.</summary>
        public static bool AndroidDefaults => androidDefaultsOverride ?? Application.platform == RuntimePlatform.Android;
        static bool? androidDefaultsOverride;
        public static void OverrideAndroidDefaults(bool? android) { androidDefaultsOverride = android; cache.Clear(); }

        /// <summary>The iOS defaults: the Medium preset and 60 fps (2026-11-14, the user's "optimize the game for the iPhone
        /// Duo": High's 100 % render scale at 120 Hz on its 1878 x 2670 inner screen is five megapixels 120 times a second,
        /// heat and throttling; Apple's chips carry Medium's 80 % upscaled by MetalFX easily, so not Android's Low). Tests set the override.</summary>
        public static bool IosDefaults => iosDefaultsOverride ?? Application.platform == RuntimePlatform.IPhonePlayer;
        static bool? iosDefaultsOverride;
        public static void OverrideIosDefaults(bool? ios) { iosDefaultsOverride = ios; cache.Clear(); }

        /// <summary>A preset option's default: the Low preset's value on Android, Medium's on iOS, else 'other'.</summary>
        static float Default(string key, float other) =>
            AndroidDefaults ? PresetValue(PresetLow, key) : IosDefaults ? PresetValue(PresetMedium, key) : other;

        /// <summary>The chase camera's vertical field of view in degrees (at 16:9; the original's is OriginalFov).</summary>
        public static float FieldOfView { get => Get("fov", OriginalFov); set => Set("fov", Mathf.Clamp(value, 55f, 95f)); }

        /// <summary>Camera shake and rumble strength, 0..1 (hits, collisions, explosions, cutscenes): 1 = the original's (the
        /// ported shakes unscaled), the default; the Cosmetic and Remake experiences set 30 % (#342).</summary>
        public static float CameraShake { get => Get("cameraShake", 1f); set => Set("cameraShake", Mathf.Clamp01(value)); }

        /// <summary>The chase camera follows at the original's damping and looks at its eased point (#114, ChaseCamera); off
        /// (default) = the remake's tighter follow (2026.10.09's: twice the rate, a slerped rotation).</summary>
        public static bool OriginalChaseCamera { get => GetBool("originalChaseCamera", false); set => SetBool("originalChaseCamera", value); }
        /// <summary>Remake (the user's request 2026-11-10): in free flight the chase camera is EVERSPACE 2's (Flight.Es2ChaseRig:
        /// a pivot ahead of the ship its rotation lags, the camera rolling with the ship and trailing its velocity, the boost's
        /// wider view); off: the chase camera above (OriginalChaseCamera's follow). On by default; the original flight style
        /// keeps the chase camera either way.</summary>
        public static bool Es2FreeFlightCamera { get => GetBool("es2FreeFlightCamera", true); set => SetBool("es2FreeFlightCamera", value); }

        // ---- controls ----------------------------------------------------------------------------------------

        /// <summary>Steering sensitivity (FlightModel.Sensitivity, 0..2.2).</summary>
        public static float Sensitivity { get => Get("sensitivity", 1f); set => Set("sensitivity", Mathf.Clamp(value, 0f, 2.2f)); }
        /// <summary>Flight steering, up / down inverted (options[0x10]'s "Invert controls", 500; every input: stick, keys,
        /// touch, tilt, mouse).</summary>
        public static bool InvertPitch { get => GetBool("invertPitch", false); set { SetBool("invertPitch", value); cache.Remove("invertTurretY"); } }
        /// <summary>Remake: flight steering, left / right inverted.</summary>
        public static bool InvertYaw { get => GetBool("invertYaw", false); set { SetBool("invertYaw", value); cache.Remove("invertTurretX"); } }
        /// <summary>Remake (a players' request): the manual turret view inverted on its own, up / down and left / right
        /// (PlayerTurret). Until set, each follows the flight's (#103's behaviour; the flight setters drop the cached value).</summary>
        public static bool InvertTurretY { get => GetBool("invertTurretY", InvertPitch); set => SetBool("invertTurretY", value); }
        public static bool InvertTurretX { get => GetBool("invertTurretX", InvertYaw); set => SetBool("invertTurretX", value); }
        /// <summary>Remake: the mining minigame's drill inverted on its own, up / down and left / right.</summary>
        public static bool InvertDrillY { get => GetBool("invertDrillY", false); set => SetBool("invertDrillY", value); }
        public static bool InvertDrillX { get => GetBool("invertDrillX", false); set => SetBool("invertDrillX", value); }
        /// <summary>Remake (#121): the cameras that turn round the ship or look around by a drag, a stick or keys inverted on
        /// their own, up / down and left / right: free look, Action Freeze, Inspect ship, the photo tools' free camera and the
        /// Mod Builder's views (not the flight's steering, which has its own pair).</summary>
        public static bool InvertOrbitY { get => GetBool("invertOrbitY", false); set => SetBool("invertOrbitY", value); }
        public static bool InvertOrbitX { get => GetBool("invertOrbitX", false); set => SetBool("invertOrbitX", value); }
        /// <summary>Remake: the camera button's cycle includes the cockpit view (FreeLookCamera.NextMode); off, only a held
        /// camera button or the "Cockpit view" binding reaches it.</summary>
        public static bool CockpitInCameraCycle { get => GetBool("cockpitInCycle", false); set => SetBool("cockpitInCycle", value); }
        /// <summary>An orbit / look camera's turn input with InvertOrbitX / InvertOrbitY applied.</summary>
        public static Vector2 OrbitTurn(Vector2 d) => new Vector2(InvertOrbitX ? -d.x : d.x, InvertOrbitY ? -d.y : d.y);
        /// <summary>Globals::mouseCursorActivated (the PC version): the mouse moves the crosshair and steers (desktop only).</summary>
        public static bool MouseSteering { get => GetBool("mouseSteering", true); set => SetBool("mouseSteering", value); }
        /// <summary>Remake: the controller hints' button icons (InputMode.Style): 0 Auto (the controller last used: Sony's
        /// PlayStation, Nintendo's Switch, any other Xbox), 1 always Xbox, 2 always PlayStation, 3 always Switch (#162).</summary>
        public static int PadGlyphs { get => Mathf.Clamp(Mathf.RoundToInt(Get("padGlyphs", PadGlyphsAuto)), 0, 3); set => Set("padGlyphs", Mathf.Clamp(value, 0, 3)); }
        public const int PadGlyphsAuto = 0, PadGlyphsXbox = 1, PadGlyphsPlayStation = 2, PadGlyphsSwitch = 3;
        /// <summary>Remake (#162, a player's request): on a Nintendo controller A (right) confirms and B (bottom) goes back,
        /// as on a Switch: InputMode swaps its buttonSouth / buttonEast in every event, so every binding and direct read
        /// follows. Off: by position, like an Xbox or PlayStation pad (the Input System's own mapping). On by default.</summary>
        public static bool NintendoLayout { get => GetBool("nintendoLayout", true); set => SetBool("nintendoLayout", value); }
        /// <summary>Remake: mouse steering's dead zone, a fraction of the steering range around the centre (0 = none, the
        /// original's: PlayerEgo::update steers by the raw offset).</summary>
        public static float MouseDeadzone { get => Get("mouseDeadzone", DefaultMouseDeadzone); set => Set("mouseDeadzone", Mathf.Clamp(value, 0f, 0.3f)); }
        public const float DefaultMouseDeadzone = 0.08f;
        /// <summary>Remake: the mouse's speed in flight (MouseMove: steering, the mining drill, free look), 1 = a pixel per
        /// count. The original's PC cursor moved at the system's pointer speed and its sensitivity option didn't apply to the
        /// mouse (PlayerEgo::up's fixed divisor 12); the Input System reads the raw counts, so a high-DPI mouse steered at
        /// full deflection after a flick (Discord "Mouse Sensitivity seems to do nothing").</summary>
        public static float MouseSensitivity { get => Get("mouseSensitivity", 1f); set => Set("mouseSensitivity", Mathf.Clamp(value, MouseSensitivityMin, MouseSensitivityMax)); }
        public const float MouseSensitivityMin = 0.1f, MouseSensitivityMax = 3f;
        /// <summary>A mouse movement (Mouse.delta) at the MouseSensitivity option.</summary>
        public static Vector2 MouseMove(Vector2 delta) => delta * MouseSensitivity;
        /// <summary>Remake: how the player's ship flies (FlightStyles): the original's (a throttle, the ship always flying
        /// forward) or free flight after EVERSPACE 2 (thrust, strafe and up / down held, inertial dampeners, the mouse aiming
        /// through a virtual joystick; Flight.FlightModel's free mode). It also switches the key layout (GameControls).
        /// Remake (2026-11-11): or Chorus's (FlightStyles.Chorus, FlightModel.StepChorus: forward-only thrust, a held boost and
        /// a held drift), with its own key layout.</summary>
        public static int FlightStyle { get => Mathf.Clamp(Mathf.RoundToInt(Get("flightStyle", FlightStyles.Original)), 0, FlightStyles.Count - 1); set => Set("flightStyle", Mathf.Clamp(value, 0, FlightStyles.Count - 1)); }
        /// <summary>Remake: EVERSPACE 2's auto-roll in free flight (FlightModel.AutoRoll): the ship rolls itself level with the
        /// horizon, gently, once it leans past 15 degrees; off by default (EVERSPACE 2 turns it on for a controller only).</summary>
        public static bool AutoRoll { get => GetBool("autoRoll", false); set => SetBool("autoRoll", value); }
        /// <summary>Remake: Discord Rich Presence (DiscordPresence, desktop).</summary>
        public static bool DiscordPresence { get => GetBool("discordPresence", true); set => SetBool("discordPresence", value); }
        /// <summary>options[0x11] = 0: the accelerometer steers (MGame::handleAccelerometer).</summary>
        public static bool TiltSteering { get => GetBool("tiltSteering", false); set => SetBool("tiltSteering", value); }
        /// <summary>options+0x18: the tilt sensitivity, 0..1 (default 1, the maximum).</summary>
        public static float TiltSensitivity { get => Get("tiltSensitivity", 1f); set => Set("tiltSensitivity", Mathf.Clamp01(value)); }
        /// <summary>Remake (Windows): a motion controller's gyro steers (ControllerGyro, JoyShockLibrary).</summary>
        public static bool GyroSteering { get => GetBool("gyroSteering", false); set => SetBool("gyroSteering", value); }
        /// <summary>Remake: the gyro's speed; 1 = a full steering offset for 20 degrees of controller rotation.</summary>
        public static float GyroSensitivity { get => Get("gyroSensitivity", 1f); set => Set("gyroSensitivity", Mathf.Clamp(value, 0.25f, 3f)); }
        /// <summary>options+0x1c / +0x20: the calibrated position (Globals::init 0.6 / 0.6).</summary>
        public static float TiltCalX { get => Get("tiltCalX", 0.6f); set => Set("tiltCalX", value); }
        public static float TiltCalZ { get => Get("tiltCalZ", 0.6f); set => Set("tiltCalZ", value); }
        public static bool TiltCalibrated { get => GetBool("tiltCalibrated", false); set => SetBool("tiltCalibrated", value); }

        /// <summary>Remake: haptic feedback strength, 0..1 (0 = off): the controller's rumble and the phone's vibration
        /// (Haptics). Full by default.</summary>
        public static float HapticsIntensity { get => Get("haptics", 1f); set => Set("haptics", Mathf.Clamp01(value)); }

        /// <summary>Controller stick dead zone (InputSettings.defaultDeadzoneMin).</summary>
        /// <summary>Remake (#61, the original's Options > Controls > Configure, options+0x54 / +0x58): where the touch
        /// controls' left group (the stick) and right cluster (fire) sit, 0 = highest, 1 = lowest the original allows;
        /// -1 = the original's defaults (S 415, F 365; TouchControls).</summary>
        public static float TouchLeftHeight { get => Get("touchLeftHeight", -1f); set => Set("touchLeftHeight", value < 0f ? -1f : Mathf.Clamp01(value)); }
        public static float TouchRightHeight { get => Get("touchRightHeight", -1f); set => Set("touchRightHeight", value < 0f ? -1f : Mathf.Clamp01(value)); }
        /// <summary>Remake (the user's request, 2026-10-27): a touch on the stick's area moves the stick under the thumb (that
        /// spot is the centre, no deflection) and it goes back to its place when let go; off = the original's fixed stick.</summary>
        public static bool FloatingTouchStick { get => GetBool("floatingTouchStick", false); set => SetBool("floatingTouchStick", value); }
        /// <summary>Remake (a player's wish, 2026-10-17): how solid the touch controls are drawn, 0.3..1 (TouchControls.Draw).</summary>
        public static float TouchOpacity { get => Mathf.Clamp(Get("touchOpacity", 1f), 0.3f, 1f); set => Set("touchOpacity", Mathf.Clamp(value, 0.3f, 1f)); }
        public static float StickDeadzone { get => Get("stickDeadzone", DefaultDeadzone); set => Set("stickDeadzone", Mathf.Clamp(value, 0.05f, 0.4f)); }

        // ---- gameplay ----------------------------------------------------------------------------------------

        /// <summary>The launch / arrival camera (LevelScript's start sequence); off = straight to the chase camera.</summary>
        /// <summary>VR flight: the cockpit's grabbable stick and throttle (Vr.VrControls) instead of only the controllers as a gamepad.</summary>
        public static bool VrGrabControls { get => GetBool("vrGrabControls", false); set => SetBool("vrGrabControls", value); }

        /// <summary>The launch / arrival fly-in camera (off in VR: a moving outside camera is a motion-sickness trigger).</summary>
        public static bool LaunchCamera { get => GetBool("launchCamera", true) && !VrFlags.Enabled; set => SetBool("launchCamera", value); }

        /// <summary>Remake: the ship flies into the hangar after docking and out of it when launching (HangarFlight).</summary>
        public static bool HangarFlights { get => GetBool("hangarFlights", false); set => SetBool("hangarFlights", value); }

        /// <summary>Remake: the tutorial popups (the flight hints, the stations' first-visit help, the map and hangar hints;
        /// FlightHints, StationMenu, HangarWindow). Off by default; a new game asks (MainMenu.StartGame). While off, a hint is
        /// not marked as shown, so turning it on later still shows it once.</summary>
        public static bool TutorialHints { get => HasSavedRule(SavedGameRules.Tutorials); set => SetSavedRule(SavedGameRules.Tutorials, value); }

        /// <summary>Informer missions (#28): false = the remake's rule (once the spy is dead, other deaths in its orbit no
        /// longer spoil the mission); true = the original's (PlayerFighter::update 0xf1c8c: any other ship dying before the
        /// docking fails it, even after the spy). A session rule (NetRules).</summary>
        public static bool InformerOriginalRule { get => Rule(R.InformerOriginalRule, "informerOriginalRule", true); set => SetRule(R.InformerOriginalRule, "informerOriginalRule", value); }
        /// <summary>The ship lock as the original picks it (Radar::draw: the first ship of the list in the box, any faction,
        /// and any completed lock replaces the old one), the default (ExperienceOriginal); off = the remake's smarter lock (CombatRadar).</summary>
        public static bool OriginalTargetLock { get => GetBool("originalTargetLock", true); set => SetBool("originalTargetLock", value); }
        /// <summary>Remake, with the smarter lock: while a hostile ship is locked and alive no neutral or friendly ship becomes
        /// a lock candidate (CombatRadar); on by default, the smarter lock's behaviour before it was its own option. Off: the
        /// priority alone (hostile first, then the nearest), so a neutral ship can be scanned while an enemy is locked.</summary>
        public static bool KeepEnemyLock { get => GetBool("keepEnemyLock", true); set => SetBool("keepEnemyLock", value); }
        /// <summary>Remake mods: how often an NPC fighter flies one of the mods' ships of its race (Modding.ModTraffic): 0 off,
        /// 1 10 %, 2 25 % (default), 3 50 %.</summary>
        /// <summary>Remake (EventRunnerEncounters): how often random encounters come: 0 off, 1 rare, 2 normal, 3 often.</summary>
        public static int RandomEncounters { get => Mathf.Clamp(Mathf.RoundToInt(Get("randomEncounters", 2)), 0, 3); set => Set("randomEncounters", Mathf.Clamp(value, 0, 3)); }
        public static int ModShipTraffic { get => Mathf.Clamp(Mathf.RoundToInt(Get("modShipTraffic", 2)), 0, 3); set => Set("modShipTraffic", Mathf.Clamp(value, 0, 3)); }
        public static float ModShipTrafficChance => ModShipTraffic switch { 1 => 0.1f, 2 => 0.25f, 3 => 0.5f, _ => 0f };
        /// <summary>The crate markers on a ship dying with cargo (Radar::draw, the original's; NpcShip.DyingWithCargo). Off
        /// (players' suggestion, for realism): no markers; aimed at, it is still salvage for the tractor beam.</summary>
        public static bool DyingCargoMarkers { get => GetBool("dyingCargoMarkers", true); set => SetBool("dyingCargoMarkers", value); }
        /// <summary>Remake (players' suggestion): NPC ships lose a cloaked target, fly to where they last saw it and go back to
        /// their routes (NpcShip.Pursuable). Off = the original: chased and aimed at, only not fired at. A session rule.</summary>
        public static bool CloakLosesPursuers { get => Rule(R.CloakLosesPursuers, "cloakLosesPursuers", false); set => SetRule(R.CloakLosesPursuers, "cloakLosesPursuers", value); }
        /// <summary>Remake (GitHub #6): now and then a free-flight orbit holds a pirate outpost or a pirate boss with escorts
        /// (TrafficPlan.AddPirateEvent), each with a bounty. A session rule.</summary>
        /// <summary>Remake, experimental (OrbitScale, the user's request 2026-11-15): the stations, gates and other structures
        /// of an orbit at 1x..6x their size, the orbit grown around them (1 = the original; single player only). Read when
        /// an orbit is built: a change shows in the next one.</summary>
        public static float StationScale
        {
            get => Snap(Get("stationScale", 1f));
            set => Set("stationScale", Snap(value));
        }
        static float Snap(float v)
        {
            float best = 1f;
            foreach (var c in World.OrbitScale.Choices) if (Mathf.Abs(c - v) < Mathf.Abs(best - v)) best = c;
            return best;
        }

        public static bool PirateEvents { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.PirateEvents, out bool on) ? on : HasSavedRule(SavedGameRules.PirateEvents); set => SetSavedRule(SavedGameRules.PirateEvents, value); }
        /// <summary>Remake (players' suggestion): the Kaamo Club mechanics sell their upgrade again, the price doubling per
        /// level (LoungeChat.ModPrice); off = the original's one of each. Levels already fitted stay either way. A session
        /// rule.</summary>
        public static bool KaamoStacking { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.KaamoStacking, out bool enabled) ? enabled : Session.StackKaamoUpgrades; set => Session.StackKaamoUpgrades = value; }
        /// <summary>Remake: with KaamoStacking, how many times one upgrade can be fitted to a ship (Session.MaxModLevel;
        /// 2..20, default 5). A session rule: the host's or the server's value in multiplayer (-kaamomaxlevel,
        /// "/set kaamomaxlevel").</summary>
        public static int KaamoMaxLevel
        {
            get => GameHooks.SessionKaamoLevel != null && GameHooks.SessionKaamoLevel(out int n) ? R.ClampKaamoLevel(n) : Session.KaamoUpgradeLimit;
            set
            {
                int v = R.ClampKaamoLevel(value);
                Session.KaamoUpgradeLimit = v;
                GameHooks.KaamoLevelChangedByHost?.Invoke(v);
            }
        }
        /// <summary>The player's own Kaamo upgrade limit (a player host's start, NetRules).</summary>
        public static int LocalKaamoLevel() => Session.KaamoUpgradeLimit;
        /// <summary>Remake (players' suggestion): a hull stored in the Kaamo Club keeps the items mounted on it (Hangar). A
        /// session rule.</summary>
        public static bool KaamoKeepsEquipment { get => Rule(R.KaamoKeepsEquipment, "kaamoKeepsEquipment", false); set => SetRule(R.KaamoKeepsEquipment, "kaamoKeepsEquipment", value); }
        /// <summary>Remake (players' suggestion): the Specter (44) and the Scimitar (49) have the U'tool built in
        /// (Ship::hasCloakIntegrated); a cloak mounted on them goes into that bay, replacing it, instead of taking an
        /// equipment slot (Hangar.HasCloakBay). Off = the original: it takes a slot. A session rule.</summary>
        public static bool CloakBay { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.CloakBay, out bool on) ? on : HasSavedRule(SavedGameRules.CloakBay); set => SetSavedRule(SavedGameRules.CloakBay, value); }
        /// <summary>Remake (players' suggestion): an EMP hit on a cloaked or charging cloak ends it at once (PlayerCloak.Break,
        /// NpcCloak.Break): the player's, a Specter's, another player's. Off = the original: nothing ends a cloak early. A
        /// session rule.</summary>
        public static bool EmpBreaksCloak { get => Rule(R.EmpBreaksCloak, "empBreaksCloak", false); set => SetRule(R.EmpBreaksCloak, "empBreaksCloak", value); }
        /// <summary>Remake (players' report, 2026-11-04: bombs going off at launch): a bomb's contact fuse arms only once it
        /// has flown Gun.BombArmingUnits (Gun.BombArmed); a second press still sets it off at once. Off = the original: any
        /// ship's hit cube (a fighter's +-1000 units) ignites it from the launch, so an enemy near the nose blew it up in
        /// front of the player.</summary>
        public static bool BombArming { get => GetBool("bombArming", false); set => SetBool("bombArming", value); }
        /// <summary>Remake (a players' request): the player's own bomb, mine and shock blasts hurt the player's ship on every
        /// difficulty (WeaponSystem.OnIgnited). Off = the original: only on Extreme (BombGun::update's hardcore check).</summary>
        public static bool OwnBlastDamage { get => GetBool("ownBlastDamage", false); set => SetBool("ownBlastDamage", value); }
        /// <summary>Remake (players' request 2026-11-10, the scanner thread): a mark where the primaries' shots meet the locked
        /// ship (UI.CombatView, TurretTargeting.Intercept). Off = the original: aim by eye.</summary>
        public static bool TargetLead { get => GetBool("targetLead", false); set => SetBool("targetLead", value); }
        /// <summary>Remake (players' report, 2026-10-17: a raider group ignored the patrols beside it and shredded the
        /// player): an NPC fighter takes the nearest hostile target in its box, the player a little likelier, and spreads out
        /// over the targets (NpcShip.UpdateSmartTargeting, NpcTargetRules). Off (default since 2026-10-18, #121: players found
        /// the fights too easy) = the original: the player first. A session rule.</summary>
        public static bool SmarterNpcTargeting { get => Rule(R.SmarterNpcTargeting, "smarterNpcTargeting", false); set => SetRule(R.SmarterNpcTargeting, "smarterNpcTargeting", value); }
        /// <summary>Remake (players' request 2026-10-24): fighters without a secondary of their own carry rockets or missiles
        /// at the difficulty's share (World.NpcShip.NpcMissileShare / NpcMissileItem). Off = the original: only the Wanted
        /// ships and Harval. A session rule.</summary>
        public static bool NpcMissiles { get => Rule(R.NpcMissiles, "npcMissiles", false); set => SetRule(R.NpcMissiles, "npcMissiles", value); }
        /// <summary>Remake (players' request 2026-10-20): fighters without a shield of their own get one of a third of their
        /// hull, recharging in 20 s (World.NpcShip.NpcShield). Off = the original: NPCs have hull only. A session rule.</summary>
        public static bool NpcShields { get => Rule(R.NpcShields, "npcShields", false); set => SetRule(R.NpcShields, "npcShields", value); }
        /// <summary>Remake (players' request 2026-10-20, "Static NPC ship & Loot scaling"): NPCs in ordinary orbits are as strong
        /// as their system is dangerous, not as the player's level, and Risky / Dangerous systems drop better loot (Flight.NpcTables
        /// .NpcRank / RollLoot). Off = the original: NPCs follow the player's level. A session rule.</summary>
        public static bool SystemScaling { get => Rule(R.SystemScaling, "systemScaling", false); set => SetRule(R.SystemScaling, "systemScaling", value); }
        /// <summary>Remake (the multiplayer career, Data.Career): the career's perks and ship mastery change the ships' stats.
        /// Off = renown, ranks and contracts only (even PvP). A session rule.</summary>
        public static bool CareerPerks { get => Rule(R.CareerPerks, "careerPerks", true); set => SetRule(R.CareerPerks, "careerPerks", value); }
        /// <summary>Remake (the multiplayer career): medals are awarded in sessions too, kept in the profile. Off = the
        /// remake's earlier rule, none in sessions. A session rule.</summary>
        public static bool SessionMedals { get => Rule(R.SessionMedals, "sessionMedals", true); set => SetRule(R.SessionMedals, "sessionMedals", value); }
        /// <summary>Remake (players' request 2026-11-13, lasers in PvP): the beams' auto-aim (WeaponSystem.BeamTarget) takes
        /// other players' ships too. On = as before (the original has no players); a session rule, set by the host.</summary>
        public static bool BeamAimPlayers { get => Rule(R.BeamAimPlayers, "beamAimPlayers", true); set => SetRule(R.BeamAimPlayers, "beamAimPlayers", value); }
        /// <summary>Remake (players' suggestion): the capital ships fight back (World.CapitalShips): escorts, stronger turrets,
        /// a killable carrier and Vossk battleship with loot, the carrier's Inflicts and its resupply dock. Off = the original.
        /// A session rule.</summary>
        public static bool CapitalShips { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.CapitalShips, out bool on) ? on : HasSavedRule(SavedGameRules.CapitalShips); set => SetSavedRule(SavedGameRules.CapitalShips, value); }
        /// <summary>Remake (players' report, 2026-10-17: since the mesh collision the fighters were hard to hit): Options >
        /// Gameplay "Ship collision", SessionRules.CollisionExact / Mixed / Original. Exact: every hull on its real shape
        /// (Flight.HullCollision). Mixed (the Remake experience): the ships a player can fly on the original's hit cube and collision
        /// sphere (HullBody.flyableShip), freighters, capital ships, stations, gates, turrets and objects on their real
        /// shape. Original: no mesh collision at all, the original's boxes, spheres and cubes everywhere. A session rule (the
        /// host's or the server's, -shipcollision; two rule bits, SessionRules.CollisionOf). The old toggle's key
        /// (preciseShipCollision, on = Exact) is read until the mode is set. Android's default is Original (2026-10-22: no
        /// hull meshes cooked or synced, HullCollision).</summary>
        public static int ShipCollision
        {
            get
            {
                if (GameHooks.SessionRule != null && GameHooks.SessionRule(R.PreciseShipCollision, out bool precise)
                    && GameHooks.SessionRule(R.OriginalCollision, out bool original))
                    return original ? R.CollisionOriginal : precise ? R.CollisionExact : R.CollisionMixed;
                return LocalCollision;
            }
            set
            {
                int mode = Mathf.Clamp(value, R.CollisionExact, R.CollisionOriginal);
                Set("shipCollision", mode);
                GameHooks.RuleChangedByHost?.Invoke(R.PreciseShipCollision, mode == R.CollisionExact);
                GameHooks.RuleChangedByHost?.Invoke(R.OriginalCollision, mode == R.CollisionOriginal);
            }
        }

        /// <summary>Remake (the GoF3 roadmap's G6): Options > Gameplay "NPC dogfighting", SessionRules.DogfightOriginalMode /
        /// DogfightModHulls (default) / DogfightAll: GoF2's way everywhere, Galaxy on Fire 3's (Flight.Gof3Dogfight: attack runs,
        /// veering off, teasing, chasing, leading shots, evasive rolls) for the mod hulls that ask for it ("traffic": { "ai":
        /// "gof3" }), or for every fighter; since 2026-11-06 also EVERSPACE 2's (Flight.Es2Dogfight: attack runs beside the target,
        /// gaining distance, tailed evasion, fleeing at 20 % hull) for every fighter ("ES2 for all", DogfightEs2All) or the hulls
        /// with "ai": "es2". A session rule (three bits, SessionRules.DogfightOf).</summary>
        public static int NpcDogfight
        {
            get
            {
                if (GameHooks.SessionRule != null && GameHooks.SessionRule(R.DogfightOriginal, out bool original)
                    && GameHooks.SessionRule(R.DogfightEvery, out bool every) && GameHooks.SessionRule(R.DogfightEs2, out bool es2))
                    return original ? R.DogfightOriginalMode : es2 ? R.DogfightEs2All : every ? R.DogfightAll : R.DogfightModHulls;
                return LocalDogfight;
            }
            set
            {
                int mode = Mathf.Clamp(value, R.DogfightOriginalMode, R.DogfightEs2All);
                Set("npcDogfight", mode);
                GameHooks.RuleChangedByHost?.Invoke(R.DogfightOriginal, mode == R.DogfightOriginalMode);
                GameHooks.RuleChangedByHost?.Invoke(R.DogfightEvery, mode == R.DogfightAll);
                GameHooks.RuleChangedByHost?.Invoke(R.DogfightEs2, mode == R.DogfightEs2All);
            }
        }

        static int LocalDogfight => Mathf.Clamp(Mathf.RoundToInt(Get("npcDogfight", R.DefaultDogfight)), R.DogfightOriginalMode, R.DogfightEs2All);

        /// <summary>Remake (2026-11-06): Options > Gameplay "NPC aiming": EVERSPACE 2's (Flight.Es2Aim: NPC fighters lead their
        /// shots, a new aim point every 0.2 s on Normal (Easy 1.3x, Hard 0.5x, Extreme 0.25x as long), a smooth miss of 0.1 deg;
        /// with Flight.Es2Director: of a crowd on one player about 6 shoot at a time) instead of GoF2's (at the centre, no
        /// lead). Off (default) = the original. A session rule, apart from "NPC dogfighting".</summary>
        public static bool Es2Aiming { get => Rule(R.Es2Aiming, "es2Aiming", false); set => SetRule(R.Es2Aiming, "es2Aiming", value); }

        /// <summary>Remake (2026-11-06): Options > Gameplay "EVERSPACE 2 NPC flight": NPC ships fly on EVERSPACE 2's physics
        /// (Flight.Es2NpcFlight: turn rates that ramp up and coast out of turns, a velocity that accelerates, brakes and drifts,
        /// path tests that steer round asteroids, stations and other obstacles) at GoF2's top speed and turn rate, instead of
        /// GoF2's (the heading nudged toward the goal at a constant speed, through asteroids). Off (default) = the original. A
        /// session rule.</summary>
        public static bool Es2NpcFlight { get => Rule(R.Es2NpcFlight, "es2NpcFlight", false); set => SetRule(R.Es2NpcFlight, "es2NpcFlight", value); }

        /// <summary>Native 6DOF combat for eligible fighters. Multiplayer hosts choose this for the session.</summary>
        public static bool SmepFighterAi { get => Rule(R.SmepFighterAi, "smepFighterAi", false); set => SetRule(R.SmepFighterAi, "smepFighterAi", value); }

        static int LocalCollision
        {
            get
            {
                float v = Get("shipCollision", -1f);
                if (v < -0.5f) return GetBool("preciseShipCollision", false) ? R.CollisionExact : R.CollisionOriginal;   // the Original experience (Android's default before it too)
                return Mathf.Clamp(Mathf.RoundToInt(v), R.CollisionExact, R.CollisionOriginal);
            }
        }

        /// <summary>The Gameplay options that change how the game plays are the session's in multiplayer (NetRules), else the
        /// player's own.</summary>
        static bool Rule(int bit, string key, bool fallback) => GameHooks.SessionRule != null && GameHooks.SessionRule(bit, out bool on) ? on : GetBool(key, fallback);
        static void SetRule(int bit, string key, bool value) { SetBool(key, value); GameHooks.RuleChangedByHost?.Invoke(bit, value); }

        /// <summary>The player's own values of the session rules (a player host's start, NetRules).</summary>
        static bool HasSavedRule(SavedGameRules rule) => (Session.GameRules & rule) != 0;

        static void SetSavedRule(SavedGameRules rule, bool on) =>
            Session.GameRules = on ? Session.GameRules | rule : Session.GameRules & ~rule;

        internal static bool LegacyKaamoStacking => GetBool("kaamoStacking", false);
        internal static int LegacyKaamoLimit => R.ClampKaamoLevel(Mathf.RoundToInt(Get("kaamoMaxLevel", R.DefaultKaamoLevel)));
        internal static bool LegacyKaamoCardAvailable => Mathf.RoundToInt(Get("kaamoVip", KaamoVipOff)) != KaamoVipOff;

        internal static SavedGameRules LegacySaveRules()
        {
            var rules = SavedGameRules.None;
            if (GetBool("pirateEvents", false)) rules |= SavedGameRules.PirateEvents;
            if (GetBool("capitalShips", false)) rules |= SavedGameRules.CapitalShips;
            if (GetBool("derelictWrecks", false)) rules |= SavedGameRules.DerelictWrecks;
            if (GetBool("cloakBay", false)) rules |= SavedGameRules.CloakBay;
            if (GetBool("blueprintAutocomplete", false)) rules |= SavedGameRules.BlueprintAutocomplete;
            if (GetBool("khadorSlipstream", false)) rules |= SavedGameRules.KhadorSlipstream;
            if (GetBool("tutorialHints", false)) rules |= SavedGameRules.Tutorials;
            return rules;
        }

        public static int LocalRules()
        {
            int m = 0;
            if (GetBool("cloakLosesPursuers", false)) m |= R.CloakLosesPursuers;
            if (HasSavedRule(SavedGameRules.PirateEvents)) m |= R.PirateEvents;
            if (HasSavedRule(SavedGameRules.CapitalShips)) m |= R.CapitalShips;
            if (GetBool("informerOriginalRule", true)) m |= R.InformerOriginalRule;
            if (Session.StackKaamoUpgrades) m |= R.KaamoStacking;
            if (GetBool("kaamoKeepsEquipment", false)) m |= R.KaamoKeepsEquipment;
            if (HasSavedRule(SavedGameRules.CloakBay)) m |= R.CloakBay;
            if (GetBool("empBreaksCloak", false)) m |= R.EmpBreaksCloak;
            if (GetBool("smarterNpcTargeting", false)) m |= R.SmarterNpcTargeting;
            if (GetBool("npcMissiles", false)) m |= R.NpcMissiles;
            if (GetBool("npcShields", false)) m |= R.NpcShields;
            if (GetBool("systemScaling", false)) m |= R.SystemScaling;
            if (GetBool("careerPerks", true)) m |= R.CareerPerks;
            if (GetBool("sessionMedals", true)) m |= R.SessionMedals;
            if (GetBool("sessionCrew", true)) m |= R.SessionCrew;
            if (GetBool("sessionFacilities", true)) m |= R.SessionFacilities;
            if (GetBool("beamAimPlayers", true)) m |= R.BeamAimPlayers;
            if (GetBool("es2Aiming", false)) m |= R.Es2Aiming;
            if (GetBool("es2NpcFlight", false)) m |= R.Es2NpcFlight;
            if (GetBool("smepFighterAi", false)) m |= R.SmepFighterAi;
            if (HasSavedRule(SavedGameRules.DerelictWrecks)) m |= R.DerelictWrecks;
            return R.WithDogfight(R.WithCollision(m, LocalCollision), LocalDogfight);
        }

        /// <summary>DialogueWindow::update: with voice, turn the page once the line has ended.</summary>
        public static bool AutoAdvanceDialogue { get => GetBool("autoAdvanceDialogue", true); set => SetBool("autoAdvanceDialogue", value); }

        /// <summary>CLAUDE.md "Blueprints": paid ingredient completion is an explicit opt-in.</summary>
        public static bool BlueprintAutocomplete { get => HasSavedRule(SavedGameRules.BlueprintAutocomplete); set => SetSavedRule(SavedGameRules.BlueprintAutocomplete, value); }

        /// <summary>Remake: a conversation in flight leaves the game running (Navigation.ConversationRuns: the controls stop,
        /// nothing fires, the story level holds); off = the original's pause (MGame::OnUpdate halts for the dialogue window).</summary>
        public static bool PlayOnInConversations { get => GetBool("playOnInConversations", false); set => SetBool("playOnInConversations", value); }

        /// <summary>Remake: single player's held fast-forward as multiplayer's cruise (Navigation.Cruise: only the player's ship
        /// flies 5x, the world keeps its pace); off = the original's time speedup (the whole game 5x). Multiplayer always cruises.</summary>
        public static bool FastForwardCruise { get => GetBool("fastForwardCruise", false); set => SetBool("fastForwardCruise", value); }

        public static bool HostileAutopilotFastForward { get => GetBool("hostileAutopilotFastForward", false); set => SetBool("hostileAutopilotFastForward", value); }

        /// <summary>Remake (#354's turret aiming, behind a switch 2026-11-19): turrets turn straight onto the target at their
        /// rates, fire within 0.14 deg and lead where it will be when the shot arrives (its measured speed, the nearest point
        /// of its hull; TurretTargeting.LeadPoint); off = the original's (TurretAim.Step's fixed-rate steps and 0.05 dead
        /// zone, the position + heading x 1500 lead; PlayerTurret::handleRotation).</summary>
        public static bool TurretLeadAim { get => GetBool("turretLeadAim", false); set => SetBool("turretLeadAim", value); }

        /// <summary>Remake (#336 / #302, behind a switch 2026-11-19): free look zooms out to 70,000 units (the original's 20,000)
        /// and the lock picks the ship nearest the middle of the view instead of the ship's own crosshair.</summary>
        public static bool RemakeFreeLook { get => GetBool("remakeFreeLook", false); set => SetBool("remakeFreeLook", value); }

        /// <summary>Remake (#340, behind a switch 2026-11-19): the emergency shield's PC version look (EnergyShield.fx: two
        /// energy bands, the screen pushed 250 / 200 px) and the cloak's refraction bent half as far (finer at today's
        /// resolutions); off = the phone original's (150 px, no bands; the cloak's 100 / 75 px). Shader global _GoF2RemasteredFx.</summary>
        public static bool RemasteredEffects { get => GetBool("remasteredEffects", false); set => SetBool("remasteredEffects", value); }

        /// <summary>Remake (Discord, BlackSrarzOP, 2026-11-04: "remove the prompt when auto traveling past a jumpgate"): the
        /// autopilot reaching the gate with a destination set (Session.ProgrammedStation elsewhere) jumps on toward it
        /// (SystemJump.DockToStream); off = the original's "Destination: X / Travel to this station?" (MGame::dockEvent). A
        /// utility, on by default, not in the game experience presets.</summary>
        public static bool AutoJumpgate { get => GetBool("autoJumpgate", true); set => SetBool("autoJumpgate", value); }

        /// <summary>Remake: the base game's Khador Slipstream (gof2:khador_slipstream, Shop.SlipstreamOff); off = the game without
        /// it: Khador doesn't offer its blueprint and a mounted one neither cruises nor leaves the system. Mod drives keep theirs.</summary>
        public static bool KhadorSlipstream { get => HasSavedRule(SavedGameRules.KhadorSlipstream); set => SetSavedRule(SavedGameRules.KhadorSlipstream, value); }

        /// <summary>Remake (players' request 2026-10-28, the user's 2026-11-29): the base game's Ka'ruuk stasis cradle
        /// (gof2:karuuk, Shop.CradleOff), Vossk shops' equipment that slows the volatile goods' build-up; off = the game
        /// without it: no shop or loot has it and a mounted one does nothing. Chosen per game, like the Slipstream.</summary>
        public static bool StasisCradle { get => HasSavedRule(SavedGameRules.StasisCradle); set => SetSavedRule(SavedGameRules.StasisCradle, value); }

        /// <summary>Remake (the user's design 2026-11-29): the crew (Data.Crew): bar pilots kept, equipped and paid by flight
        /// time, who level up and die for good; off = the original's bar wingmen only. Per game; single player only.</summary>
        /// <summary>Remake (the user's request 2026-11-30, crew in multiplayer): in a session the session's rule "crew" (on by
        /// default; the crew fly as the player's wingmen, which every game already sees), else the game's own rule.</summary>
        public static bool CrewRule { get => NetSession.Active ? Rule(R.SessionCrew, "sessionCrew", true) : HasSavedRule(SavedGameRules.Crew); set => SetSavedRule(SavedGameRules.Crew, value); }

        /// <summary>Remake (the user's request 2026-11-30: "behind a setting, so players who want the original still can"):
        /// station facilities (Data.Facilities). Per game, part of the remake extras; in a session the session's rule
        /// "facilities" (on by default). Off: no Facility button; facilities already built stay saved and wait.</summary>
        public static bool FacilitiesRule { get => NetSession.Active ? Rule(R.SessionFacilities, "sessionFacilities", true) : HasSavedRule(SavedGameRules.Facilities); set => SetSavedRule(SavedGameRules.Facilities, value); }

        /// <summary>Remake (players' wish, Discord 2026-10-18: freighter wrecks that keep turning up): now and then an orbit
        /// holds a derelict freighter to hack for its cargo (TrafficPlan.Build, Traffic.OnHackWon). A session rule (the
        /// orbit's runner rolls the wreck for everyone there); off = the original, whose only wrecks are the five hidden
        /// blueprints'.</summary>
        public static bool DerelictWrecks { get => GameHooks.SessionRule != null && GameHooks.SessionRule(R.DerelictWrecks, out bool on) ? on : HasSavedRule(SavedGameRules.DerelictWrecks); set => SetSavedRule(SavedGameRules.DerelictWrecks, value); }

        // ---- game experience (remake, the user's request 2026-11-04) --------------------------------------------------

        /// <summary>Legacy combined experience IDs and historical values for migration. Active policies and scoped
        /// selectors use ExperiencePresets; manual changes retain Custom until a named policy is explicitly selected.</summary>
        public const int ExperienceOriginal = 0, ExperienceCosmetic = 1, ExperienceRemake = 2, ExperienceCustom = 3;

        // Historical columns for migration only. Active named policies live in ExperiencePresets.
        public static readonly string[] ExperienceKeys =
        {
            "launchCamera", "dyingCargoMarkers", "hangarFlights", "animatedDialogue", "pirateEvents", "capitalShips",
            "kaamoStacking", "kaamoKeepsEquipment", "kaamoVip", "cloakBay", "informerOriginalRule", "originalTargetLock", "keepEnemyLock",
            "cloakLosesPursuers", "empBreaksCloak", "smarterNpcTargeting", "shipCollision", "playOnInConversations", "fastForwardCruise",
            "khadorSlipstream", "markerDistance", "bombArming", "derelictWrecks",
            "rebuiltPlanets", "cameraShake", "remasteredEffects", "blueprintAutocomplete", "hostileAutopilotFastForward",
            "turretLeadAim", "remakeFreeLook",
            "kaamoSpecialUiFeatures",
        };

        // One row per preset, in ExperienceKeys' order. The first two are the original's own features (on everywhere; turned
        // off they make it Custom). shipCollision: SessionRules.Collision*; kaamoVip: KaamoVip*.
        static readonly float[][] Experiences =
        {
            //      launch cargo hangar anim pirate capital stack keep vip     bay informerO lockO keepLock cloakLoses emp smartNpc collision  conv cruise slip distance bombArming derelicts
            //      planets3D shake remasteredFx autocomplete hostileSpeedup turretLead freeLook kaamoUi
            new[] { 1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, KaamoVipOff,  0f, 1f, 1f, 1f, 0f, 0f, 0f, R.CollisionOriginal, 0f, 0f, 0f, 0f, 0f, 0f,
                    0f, 1f, 0f, 0f, 0f, 0f, 0f, 0f },
            new[] { 1f, 1f, 1f, 1f, 0f, 0f, 0f, 0f, KaamoVipOff,  0f, 1f, 1f, 1f, 0f, 0f, 0f, R.CollisionOriginal, 0f, 0f, 0f, 0f, 0f, 0f,
                    1f, 0.3f, 1f, 0f, 0f, 0f, 0f, 1f },
            new[] { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, KaamoVipCard, 1f, 0f, 0f, 1f, 1f, 1f, 1f, R.CollisionMixed,    1f, 1f, 1f, 1f, 1f, 1f,
                    1f, 0.3f, 1f, 1f, 1f, 1f, 1f, 1f },
        };

        /// <summary>'key''s value in 'experience' (ExperienceOriginal..ExperienceRemake).</summary>
        public static float ExperienceValue(int experience, string key) =>
            Experiences[Mathf.Clamp(experience, 0, Experiences.Length - 1)][Array.IndexOf(ExperienceKeys, key)];

        /// <summary>Independent complete policies: 0 Original, 1 Remake, 2 Custom. Tools and save difficulty are separate.</summary>
        public static bool CustomGameplayExperience => GetBool("gameplayExperienceCustom", true);
        public static bool CustomCosmeticExperience => GetBool("cosmeticExperienceCustom", true);
        public static void SelectCustomExperience(bool cosmetics) => SetBool(cosmetics ? "cosmeticExperienceCustom" : "gameplayExperienceCustom", true);
        public static void SelectCustomGameplayExperience() => SelectCustomExperience(false);

        public static int CurrentScopedExperience(bool cosmetics)
        {
            if (cosmetics ? CustomCosmeticExperience : CustomGameplayExperience) return 2;
            for (int choice = 0; choice < 2; choice++)
            {
                bool matches = true;
                foreach (var value in ExperiencePresets.ForScope(cosmetics))
                    if (!Mathf.Approximately(StoredScopedValue(value), value.ForChoice(choice)))
                    { matches = false; break; }
                if (matches) return choice;
            }
            return 2;
        }

        static float StoredScopedValue(ExperiencePresets.Value value) => value.Key switch
        {
            "shipCollision" => LocalCollision,
            "npcDogfight" => LocalDogfight,
            "kaamoMaxLevel" => LocalKaamoLevel(),
            _ => Get(value.Key, value.Original),
        };

        public static void ApplyScopedExperience(bool cosmetics, int choice)
        {
            if (choice == 2) { SelectCustomExperience(cosmetics); return; }
            if (choice < 0 || choice > 1) return;
            SetQuiet(cosmetics ? "cosmeticExperienceCustom" : "gameplayExperienceCustom", 0f);
            foreach (var value in ExperiencePresets.ForScope(cosmetics)) SetQuiet(value.Key, value.ForChoice(choice));
            if (!cosmetics) Modding.ModGameOptions.ResetSettings();
            PlayerPrefs.Save();
            if (!cosmetics) NotifyExperienceRules();
            RaiseChanged();
        }

        /// <summary>The welcome screen's combined choice, using the same complete policies as the scoped selectors.
        /// Cosmetic means Remake presentation with Original gameplay. Custom leaves both scopes unchanged.</summary>
        public static void ApplyExperience(int experience)
        {
            if (experience < 0 || experience >= Experiences.Length) return;
            ApplyScopedExperience(true, experience == ExperienceOriginal ? 0 : 1);
            ApplyScopedExperience(false, experience == ExperienceRemake ? 1 : 0);
        }

        static void NotifyExperienceRules()
        {
            int rules = LocalRules();
            foreach (int bit in new[] { R.CloakLosesPursuers, R.InformerOriginalRule,
                                        R.KaamoKeepsEquipment, R.EmpBreaksCloak, R.SmarterNpcTargeting, R.NpcMissiles, R.NpcShields, R.SystemScaling,
                                        R.Es2Aiming, R.Es2NpcFlight, R.SmepFighterAi, R.DogfightOriginal, R.DogfightEvery, R.DogfightEs2 })
                GameHooks.RuleChangedByHost?.Invoke(bit, (rules & bit) != 0);
            int collision = LocalCollision;
            GameHooks.RuleChangedByHost?.Invoke(R.PreciseShipCollision, collision == R.CollisionExact);
            GameHooks.RuleChangedByHost?.Invoke(R.OriginalCollision, collision == R.CollisionOriginal);
            GameHooks.KaamoLevelChangedByHost?.Invoke(LocalKaamoLevel());
        }

        /// <summary>The combined explicitly selected policies, or Custom after manual scoped changes.</summary>
        public static int CurrentExperience()
        {
            int cosmetics = CurrentScopedExperience(true), gameplay = CurrentScopedExperience(false);
            if (cosmetics == 0 && gameplay == 0) return ExperienceOriginal;
            if (cosmetics == 1 && gameplay == 0) return ExperienceCosmetic;
            if (cosmetics == 1 && gameplay == 1) return ExperienceRemake;
            return ExperienceCustom;
        }

        /// <summary>An experience option as the player set it (its default when never set; the collision mode as read).</summary>
        static float StoredExperienceValue(string key) => key switch
        {
            "shipCollision" => LocalCollision,

            _ => Get(key, ExperienceValue(ExperienceOriginal, key)),
        };

        /// <summary>The defaults before 2026-11-04 (the remake's, before the Original experience became the default), in
        /// ExperienceKeys' order: MigrateExperienceDefaults keeps them for a player who played before.</summary>
        static readonly float[] DefaultsBefore =
            { 1f, 1f, 1f, 1f, 1f, 0f, 1f, 1f, KaamoVipCard, 1f, 0f, 0f, 1f, 0f, 1f, 0f, R.CollisionMixed, 0f, 0f, 1f, 0f, 0f, 0f,
              0f, 1f, 0f, 1f, 0f, 0f, 0f, 1f };   // (blueprint autocomplete was always on then)
        const string ExperienceVersionKey = "experienceDefaults";
        /// <summary>The migration's version: 2 = the experience options added after the presets (AddedExperienceKeys), one
        /// more for each of them after the first.</summary>
        const float ExperienceVersion = 11f;
        /// <summary>Experience options added after 2026-11-04's presets, oldest first.</summary>
        static readonly string[] AddedExperienceKeys =
        {
            "bombArming", "derelictWrecks",
            "rebuiltPlanets", "cameraShake", "remasteredEffects", "blueprintAutocomplete", "hostileAutopilotFastForward",
            "turretLeadAim", "remakeFreeLook",
            "kaamoSpecialUiFeatures",
        };

        /// <summary>Once (Bootstrap, before any option is read): an install that was played before the Original experience
        /// became the default keeps what it played with: every experience option it never set is stored at its old default
        /// (Android's collision stays Original). This PR proposes Remake for both scopes on a fresh install.</summary>
        public static void MigrateExperienceDefaults()
        {
            if (PlayerPrefs.HasKey(Prefix + ExperienceVersionKey))
            {
                if (PlayerPrefs.GetFloat(Prefix + ExperienceVersionKey) >= ExperienceVersion) return;
                KeepPresetForAddedKeys();
                PlayerPrefs.SetFloat(Prefix + ExperienceVersionKey, ExperienceVersion);
                PlayerPrefs.Save();
                return;
            }
            if (PlayedBefore())
            {
                PlayerPrefs.SetFloat(Prefix + PlayedKey, 1f);
                for (int i = 0; i < ExperienceKeys.Length; i++)
                {
                    string key = ExperienceKeys[i];
                    if (PlayerPrefs.HasKey(Prefix + key)) continue;
                    float old = DefaultsBefore[i];
                    if (key == "shipCollision")
                        old = PlayerPrefs.HasKey(Prefix + "preciseShipCollision") && PlayerPrefs.GetFloat(Prefix + "preciseShipCollision") > 0.5f ? R.CollisionExact
                            : AndroidDefaults ? R.CollisionOriginal : old;
                    SetQuiet(key, old);
                }
            }
            else
            {
                ApplyScopedExperience(true, 1);
                ApplyScopedExperience(false, 1);
            }
            PlayerPrefs.SetFloat(Prefix + ExperienceVersionKey, ExperienceVersion);
            PlayerPrefs.Save();
            cache.Clear();
        }

        /// <summary>An install migrated before an experience option was added (AddedExperienceKeys): a player whose other
        /// experience options match a preset gets that preset's value for each new option never set, so the row keeps
        /// showing Remake (or Cosmetic) instead of turning Custom; anything else keeps the new option's default (the
        /// original's).</summary>
        static void KeepPresetForAddedKeys()
        {
            for (int e = 0; e < Experiences.Length; e++)
            {
                bool all = true;
                for (int i = 0; i < ExperienceKeys.Length && all; i++)
                {
                    string key = ExperienceKeys[i];
                    if (Array.IndexOf(AddedExperienceKeys, key) >= 0 && !PlayerPrefs.HasKey(Prefix + key)) continue;
                    all = Mathf.Approximately(StoredExperienceValue(key), Experiences[e][i]);
                }
                if (!all) continue;
                foreach (var key in AddedExperienceKeys)
                    if (!PlayerPrefs.HasKey(Prefix + key)) SetQuiet(key, Experiences[e][Array.IndexOf(ExperienceKeys, key)]);
                return;
            }

            // A profile selected under the complete policy can also need an added preference. Keep historical
            // matching above for old releases; never rewrite their stored rules to match today's policy.
            foreach (bool cosmetics in new[] { true, false })
            {
                if (cosmetics ? CustomCosmeticExperience : CustomGameplayExperience) continue;
                for (int choice = 0; choice < 2; choice++)
                {
                    bool matches = true;
                    foreach (var value in ExperiencePresets.ForScope(cosmetics))
                    {
                        if (Array.IndexOf(AddedExperienceKeys, value.Key) >= 0 && !PlayerPrefs.HasKey(Prefix + value.Key)) continue;
                        if (!Mathf.Approximately(StoredScopedValue(value), value.ForChoice(choice))) { matches = false; break; }
                    }
                    if (!matches) continue;
                    foreach (var value in ExperiencePresets.ForScope(cosmetics))
                        if (Array.IndexOf(AddedExperienceKeys, value.Key) >= 0 && !PlayerPrefs.HasKey(Prefix + value.Key))
                            SetQuiet(value.Key, value.ForChoice(choice));
                    break;
                }
            }
        }

        /// <summary>Any option set or any game saved: the install was played before.</summary>
        static bool PlayedBefore()
        {
            if (PlayerPrefs.HasKey(Prefix + "language")) return true;
            foreach (var group in new[] { SoundKeys, GraphicsKeys, ControlsKeys, GameplayKeys, CosmeticsKeys, AccessibilityKeys, LanguageKeys })
                foreach (var key in group)
                    if (PlayerPrefs.HasKey(Prefix + key)) return true;
            for (int i = 0; i < SaveGame.SlotCount; i++)
                if (SaveGame.Exists(i)) return true;
            return false;
        }

        /// <summary>Remake: the welcome screen (MainMenu.ShowWelcome) was seen; it shows once, on the first start.</summary>
        public static bool WelcomeShown { get => GetBool("welcomeShown", false); set => SetBool("welcomeShown", value); }

        /// <summary>The welcome screen's version of the install: false when it was played before (the screen then only points
        /// at the new row, the options kept).</summary>
        public static bool FreshInstall => !PlayerPrefs.HasKey(Prefix + PlayedKey);
        const string PlayedKey = "experienceDefaults.played";

        /// <summary>The VIP membership mode controls the upgrade discount only.</summary>
        public static int KaamoVipMode { get => Session.KaamoVipRule; set => Session.KaamoVipRule = value == KaamoVipOff ? KaamoVipOff : KaamoVipCard; }
        /// <summary>Free Kaamo storage tools, enabled by default and independent of membership.</summary>
        public static bool KaamoSpecialUiFeatures { get => GetBool("kaamoSpecialUiFeatures", true); set => SetBool("kaamoSpecialUiFeatures", value); }
        public const int KaamoVipCard = 0, KaamoVipOff = 2;
        /// <summary>Remake (PR #282): the shop and storage list items by category, then tech level (Hangar.ShopItems); off
        /// (default) by item index, as the original's Item::mixItems.</summary>
        public static bool ShopByCategory { get => GetBool("shopByCategory", false); set => SetBool("shopByCategory", value); }

        /// <summary>Remake: the dialogue and radio text types in with pacing, shouting, actions and tinted names
        /// (TextReveal); off = the original's plain page at once.</summary>
        public static bool AnimatedDialogue { get => GetBool("animatedDialogue", false); set => SetBool("animatedDialogue", value); }

        /// <summary>The keyboard / controller hint rows of the HUDs (the touch controls always show).</summary>
        public static bool InputHints { get => GetBool("inputHints", false); set => SetBool("inputHints", value); }
        /// <summary>Remake (the user's wish 2026-11-29: "less in your face"): the station's "Level N · XP to level N+1" line and
        /// the level-up notices (UI.PlayerLevel); off hides them. The Status window still shows the level.</summary>
        public static bool ShowPlayerLevel { get => GetBool("showPlayerLevel", true); set => SetBool("showPlayerLevel", value); }
        /// <summary>Remake multiplayer (the user's request 2026-11-29: "chat via radio"): in flight, the other players' lines
        /// (this orbit, the squad, the faction, a whisper) also play in the radio box with their face (ChatView).</summary>
        public static bool ChatOnRadio { get => GetBool("chatOnRadio", true); set => SetBool("chatOnRadio", value); }

        // ---- Remake multiplayer voice chat (the user's request 2026-11-30; NetVoice, Options > Sound)
        /// <summary>Voice chat in multiplayer sessions (Vivox): off = no sign-in to the voice service at all.</summary>
        public static bool VoiceChat { get => GetBool("voiceChat", true); set => SetBool("voiceChat", value); }
        public const int VoiceHold = 0, VoiceToggle = 1, VoiceOpenMic = 2;
        /// <summary>How the microphone opens: 0 push to talk (held), 1 push to talk (a press starts, the next ends), 2 open
        /// mic (the voice service's voice detection; the squad key still talks to the squad).</summary>
        public static int VoiceMode { get => Mathf.Clamp(Mathf.RoundToInt(Get("voiceMode", VoiceHold)), 0, 2); set => Set("voiceMode", Mathf.Clamp(value, 0, 2)); }
        /// <summary>The other pilots' voices, 0..1 (on top of the master volume).</summary>
        public static float VoiceChatVolume { get => Get("voiceChatVolume", 1f); set => Set("voiceChatVolume", Mathf.Clamp01(value)); }
        /// <summary>The microphone's level, 0..1 (0.5 = as recorded; the voice service's -50..50).</summary>
        public static float VoiceMicVolume { get => Get("voiceMicVolume", 0.5f); set => Set("voiceMicVolume", Mathf.Clamp01(value)); }
        /// <summary>Open mic: how readily it opens, 0..1 (the voice detection's sensitivity, 0.43 its default).</summary>
        public static float VoiceSensitivity { get => Get("voiceSensitivity", 0.43f); set => Set("voiceSensitivity", Mathf.Clamp01(value)); }
        public const int VoiceFxFull = 0, VoiceFxLight = 1, VoiceFxOff = 2;
        /// <summary>The comms sound on other pilots' voices (VoiceRadio): 0 full (static, distance, interference, squelch),
        /// 1 light (the comms band only, a clean signal), 2 off (the voices as recorded).</summary>
        public static int VoiceEffects { get => Mathf.Clamp(Mathf.RoundToInt(Get("voiceEffects", VoiceFxFull)), 0, 2); set => Set("voiceEffects", Mathf.Clamp(value, 0, 2)); }
        /// <summary>The click and static of one's own key-up / release (push to talk).</summary>
        public static bool VoiceKeySounds { get => GetBool("voiceKeySounds", true); set => SetBool("voiceKeySounds", value); }
        /// <summary>The "who is talking" names beside the chat.</summary>
        public static bool VoiceTalkingLabel { get => GetBool("voiceTalkingLabel", true); set => SetBool("voiceTalkingLabel", value); }
        /// <summary>The microphone by the voice service's device name; "" = the system's default.</summary>
        public static string VoiceMic
        {
            get => PlayerPrefs.GetString(Prefix + "voiceMic", "");
            set { PlayerPrefs.SetString(Prefix + "voiceMic", value ?? ""); PlayerPrefs.Save(); RaiseChanged(); }
        }
        /// <summary>Remake (immersion): how much of the flight HUD shows (FlightHud: `.hud-minimal` / `.hud-off`). 0 Full;
        /// 1 Minimal = the crosshair, lock ring, action prompt, missile warning, charge bar and HUD messages; 2 Off = only
        /// the HUD messages. Menus, conversations, the radio, the minigames and the touch controls always show.</summary>
        public const int HudFull = 0, HudMinimal = 1, HudOff = 2;
        /// <summary>Remake (Data.Crew, the user's wish): what a crew pilot's hold does when they die: every stack drops as
        /// crates, half of each (rounded up), or it is all destroyed.</summary>
        public const int CrewCargoAll = 0, CrewCargoHalf = 1, CrewCargoNone = 2;
        public static int CrewCargoDrop { get => Mathf.Clamp(Mathf.RoundToInt(Get("crewCargoDrop", CrewCargoHalf)), CrewCargoAll, CrewCargoNone); set => Set("crewCargoDrop", Mathf.Clamp(value, CrewCargoAll, CrewCargoNone)); }
        public static int HudMode { get => Mathf.Clamp(Mathf.RoundToInt(Get("hudMode", HudFull)), HudFull, HudOff); set => Set("hudMode", Mathf.Clamp(value, HudFull, HudOff)); }
        /// <summary>Remake (docs/UI-DESIGN.md "HUD"): the flight HUD's panels (status bars, readouts, lock plate, messages,
        /// hints, crosshair) at 70..150 % of their size, apart from the menus' Interface size (FlightHud.ApplyHudLook).</summary>
        public static int HudScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("hudScale", 100f)), 70, 150); set => Set("hudScale", Mathf.Clamp(value, 70, 150)); }
        /// <summary>Remake (#171, a player's request: the controller buttons' frames came out large at a big Interface /
        /// Text size): the key and button hint rows of the flight HUD, the station and the star map at 50..100 % of their
        /// size, apart from those (InputGlyph.TrackHintsOption; in flight times the HUD size, FlightHud.ApplyHudLook).</summary>
        public static int HintScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("hintScale", 100f)), 50, 100); set => Set("hintScale", Mathf.Clamp(value, 50, 100)); }
        /// <summary>Remake: the flight HUD's markings at 30..100 % opacity (the messages, the radio and the menus stay
        /// opaque; FlightHud.ApplyHudLook).</summary>
        public static int HudOpacityPercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("hudOpacity", 100f)), 30, 100); set => Set("hudOpacity", Mathf.Clamp(value, 30, 100)); }
        /// <summary>Remake (players' request, 2026-10-17: the far ship's dot hid the ship): a far ship's on-screen marker
        /// (CombatView, UI.FarShipMarkers). 0 Original: the filled dot over the ship, the ring when locked; 1 Ring: the lock
        /// ring's arcs without its centre around the ship; 2 Small dot: a small dot just above the ship. Locked, the remake's
        /// styles take the faction bracket around the ship. Per player.</summary>
        public const int FarMarkerOriginal = 0, FarMarkerRing = 1, FarMarkerSmallDot = 2;
        public static int FarShipMarkers { get => Mathf.Clamp(Mathf.RoundToInt(Get("farShipMarkers", FarMarkerOriginal)), FarMarkerOriginal, FarMarkerSmallDot); set => Set("farShipMarkers", Mathf.Clamp(value, FarMarkerOriginal, FarMarkerSmallDot)); }
        /// <summary>Remake: the distance under every far ship's on-screen marker, not only the locked one's (CombatView).</summary>
        public static bool MarkerDistance { get => GetBool("markerDistance", false); set => SetBool("markerDistance", value); }
        /// <summary>Remake: the systems' distances between the systems (Data.InterstellarSpace; UI.NavigationView), on by default.</summary>
        public static bool InterstellarDistance { get => GetBool("interstellarDistance", true); set => SetBool("interstellarDistance", value); }
        /// <summary>Remake: every primary weapon item sounds its own shots (the original: only the first primary gun).</summary>
        public static bool EachWeaponSound { get => GetBool("eachWeaponSound", false); set => SetBool("eachWeaponSound", value); }
        /// <summary>Remake (#165, a player's request): the Supernova Challenge's combo sounds (SV_Mode_01..10: the combo
        /// growing, its bonus paid; ChallengeOrbit.PlaySound) play, as in the original (default).</summary>
        public static bool ChallengeComboSounds { get => GetBool("challengeComboSounds", true); set => SetBool("challengeComboSounds", value); }
        /// <summary>Remake (the user's request, 2026-11-15): the Supernova Challenge's orbit also holds what the original's
        /// createMission 0xb7 makes besides the Specters: the burning platform, the Terran carrier and four Rhinos shuttling
        /// between them (World.ChallengeOrbit.SpawnScenery). Off by default: the original's round shows none of them (#179).
        /// The challenge's start dialog asks each time and keeps the answer here (MainMenu.ShowChallengeStart).</summary>
        public static bool ChallengeScenery { get => GetBool("challengeScenery", false); set => SetBool("challengeScenery", value); }
        /// <summary>Remake (#165): a medal's toast sounds the remake's chime (default), the original's info blip (what the
        /// original played) or nothing (StationMenu.ShowMedalToast).</summary>
        public const int MedalSoundChime = 0, MedalSoundOriginal = 1, MedalSoundOff = 2;
        public static int MedalSound { get => Mathf.Clamp(Mathf.RoundToInt(Get("medalSound", MedalSoundChime)), MedalSoundChime, MedalSoundOff); set => Set("medalSound", Mathf.Clamp(value, MedalSoundChime, MedalSoundOff)); }
        /// <summary>Remake (a player's request, 2026-11-04): a flight music track plays (default) or is skipped (MusicTracks:
        /// a battle track off leaves the calm track playing).</summary>
        public static bool MusicTrackOn(string track)
        {
            MigrateMusicTrackGroups();
            foreach (var member in MusicTracks.Group(track)) if (!GetBool(MusicTracks.Key(member), true)) return false;
            return true;
        }
        public static void SetMusicTrackOn(string track, bool on)
        {
            MigrateMusicTrackGroups();
            foreach (var member in MusicTracks.Group(track)) SetBool(MusicTracks.Key(member), on);
        }

        /// <summary>CLAUDE.md "Music tracks off": enable every group once on upgrade, then keep the player's choices.</summary>
        static void MigrateMusicTrackGroups()
        {
            if (defaultReads >= 0 || GetBool("musicTrackGroups.v1", false)) return;
            foreach (var member in MusicTracks.All) SetQuiet(MusicTracks.Key(member), 1f);
            SetQuiet("musicTrackGroups.v1", 1f);
            PlayerPrefs.Save();
        }
        /// <summary>Remake: the touch fire button's double-press autofire latch on the keyboard / mouse / controller fire
        /// binding (the PC version had none).</summary>
        public static bool KeyAutofire { get => GetBool("keyAutofire", false); set => SetBool("keyAutofire", value); }
        /// <summary>Remake (#37): Level out also brings the nose to the horizon (FlightModel.LevelPitch); off (the default since
        /// 2026-10-27, the user's request: it pulled the nose back as soon as pitch was let go) = the original's roll only,
        /// which steering doesn't end.</summary>
        public static bool LevelPitch { get => GetBool("levelPitch", false); set => SetBool("levelPitch", value); }
        /// <summary>Remake (2026-11-02): the headlights are on (Flight.Headlights; EVERSPACE 2's bHeadlightsEnabled, on by
        /// default). Switched by the Headlights key, not an options row.</summary>
        public static bool Headlights { get => GetBool("headlights", true); set => SetBool("headlights", value); }
        /// <summary>Remake (2026-11-02): free flight's boost key is a toggle, a press to start and one to stop (EVERSPACE 2's
        /// "boost as toggle" setting, per input device there; ShipController); off = held, the default.</summary>
        public static bool BoostToggle { get => GetBool("boostToggle", false); set => SetBool("boostToggle", value); }
        /// <summary>Remake (2026-11-02): running into a station, gate, freighter or asteroid costs hull by the speed of the
        /// impact, after EVERSPACE 2's collision damage (PlayerCollision); off = the original's rules (asteroids 20, the
        /// rest none).</summary>
        public static bool CollisionDamage { get => GetBool("collisionDamage", false); set => SetBool("collisionDamage", value); }
        /// <summary>Remake (desktop): no sound while the window isn't focused (Bootstrap; the volume, not AudioListener.pause,
        /// which the pause menu uses).</summary>
        public static bool MuteInBackground { get => GetBool("muteInBackground", false); set => SetBool("muteInBackground", value); }
        /// <summary>Remake: the frame rate on screen (FpsCounter, placed by FpsPosition).</summary>
        public static bool ShowFps { get => GetBool("showFps", false); set => SetBool("showFps", value); }

        // Remake (2026-11-28, the user's request): the built-in screen recorder's settings (UI.ScreenRecorder, Options >
        // Graphics "Recording"; docs/notes/platforms.md "Screen recorder"). Phones start lighter (720p, 30 fps).
        /// <summary>The clip's height: RecordHeights[i] lines, 0 = the screen's own (never above the screen's).</summary>
        public static readonly int[] RecordHeights = { 0, 2160, 1440, 1080, 720, 480 };
        public static int RecordResolution
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordResolution", Application.isMobilePlatform ? 4 : 3)), 0, RecordHeights.Length - 1);
            set => Set("recordResolution", Mathf.Clamp(value, 0, RecordHeights.Length - 1));
        }
        public static readonly int[] RecordFrameRates = { 24, 30, 60 };
        public static int RecordFrameRate
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordFrameRate", Application.isMobilePlatform ? 1 : 2)), 0, RecordFrameRates.Length - 1);
            set => Set("recordFrameRate", Mathf.Clamp(value, 0, RecordFrameRates.Length - 1));
        }
        /// <summary>Low / Medium / High / Very high: the bits per pixel per frame of RecordBitsPerPixel.</summary>
        public static readonly float[] RecordBitsPerPixel = { 0.05f, 0.09f, 0.14f, 0.22f };
        public static int RecordQuality
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordQuality", 2)), 0, RecordBitsPerPixel.Length - 1);
            set => Set("recordQuality", Mathf.Clamp(value, 0, RecordBitsPerPixel.Length - 1));
        }
        /// <summary>The game's sound in the clip.</summary>
        public static bool RecordSound { get => GetBool("recordSound", true); set => SetBool("recordSound", value); }
        /// <summary>The HUD and menus in the clip (the user's request: "choose include the ui or not"); off: the 3D picture only.</summary>
        public static bool RecordInterface { get => GetBool("recordInterface", true); set => SetBool("recordInterface", value); }
        public const int RecordIndicatorOff = 0, RecordIndicatorStart = 1, RecordIndicatorAlways = 2;
        /// <summary>The red REC mark on screen: off, its first seconds only, or all along. Never in the clip (drawn after
        /// the frame is taken).</summary>
        public static int RecordIndicator
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordIndicator", RecordIndicatorAlways)), 0, 2);
            set => Set("recordIndicator", Mathf.Clamp(value, 0, 2));
        }
        /// <summary>Modified: the mouse cursor drawn in the interface's style (GameCursor) instead of the system's.</summary>
        public static bool GameCursor { get => GetBool("gameCursor", true); set => SetBool("gameCursor", value); }
        /// <summary>Remake: the game mouse cursor's size in percent (Options > Accessibility "Cursor size", GameCursor).</summary>
        public static int CursorSizePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("cursorSize", 100f)), 50, 200); set => Set("cursorSize", Mathf.Clamp(value, 50, 200)); }

        /// <summary>Remake: where the FPS counter sits (Options > Graphics "FPS counter position", FpsCounter): the four corners
        /// and the middles of the four sides, top centre by default.</summary>
        public const int FpsTopLeft = 0, FpsTop = 1, FpsTopRight = 2, FpsLeft = 3, FpsRight = 4, FpsBottomLeft = 5, FpsBottom = 6, FpsBottomRight = 7;
        public static int FpsPosition { get => Mathf.Clamp(Mathf.RoundToInt(Get("fpsPosition", FpsTop)), FpsTopLeft, FpsBottomRight); set => Set("fpsPosition", Mathf.Clamp(value, FpsTopLeft, FpsBottomRight)); }
        /// <summary>Remake: Options > Accessibility "Interface size", a percentage of the automatic UI scale (UiLayout: the device
        /// class and the pixel floor), 80..150, 100 by default.</summary>
        public static int UiScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("uiScale", 100f)), 80, 150); set => Set("uiScale", Mathf.Clamp(value, 80, 150)); }

        /// <summary>Remake: Options > Accessibility "Text size", a percentage of the type scale (UiLayout: the root's
        /// ui-text-N class redefines the --text-* sizes, code takes UiLayout.Type), 100..200 (XAG 101: text to 200 %).</summary>
        public static int UiTextScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("uiTextScale", 100f)), 100, 200); set => Set("uiTextScale", Mathf.Clamp(value, 100, 200)); }

        /// <summary>Remake: Options > Accessibility "High contrast": opaque panels, brighter secondary text and lines
        /// (GoF2Common.uss .ui-high-contrast).</summary>
        public static bool HighContrast { get => GetBool("highContrast", false); set => SetBool("highContrast", value); }
        /// <summary>Remake (players' wish): Options > Cosmetics > UI "Interface style" Original: the menus drawn with the original game's
        /// panels, buttons and colours (UiLayout's root class ui-style-original, GoF2Original.uss); the layouts and the remake's
        /// screens and features stay. Off (default) = the remake's look.</summary>
        public static bool OriginalUi { get => GetBool("originalUi", false); set => SetBool("originalUi", value); }

        /// <summary>Remake: Options > Accessibility "Reduce motion": no sliding / fading UI transitions (.ui-reduce-motion,
        /// the station menu's fly-out).</summary>
        public static bool ReduceMotion { get => GetBool("reduceMotion", false); set => SetBool("reduceMotion", value); }

        /// <summary>Modified (a player's wish): Options > Accessibility "Dialogue highlights": the animated dialogue's names,
        /// places, ships, items and races in colour, with their icons (TextReveal). Off (default) = plain text.</summary>
        public static bool DialogueHighlights { get => GetBool("dialogueHighlights", false); set => SetBool("dialogueHighlights", value); }

        /// <summary>Remake: Options > Accessibility "Colour-blind markers": friendly markers blue instead of green, so they
        /// stand apart from the red hostile ones for red-green colour blindness (CombatView).</summary>
        public static bool ColorblindMarkers { get => GetBool("colorblindMarkers", false); set => SetBool("colorblindMarkers", value); }

        /// <summary>Options > Accessibility "Interface font" (UiFont): "" automatic Klavika / Calibri / Inter, "file:<name>" a font file
        /// imported into the Fonts folder, "system:<family> - <style>" an installed one.</summary>
        public static string UiFont
        {
            get => uiFont ??= PlayerPrefs.GetString(Prefix + "uiFont", "");
            set
            {
                value ??= "";
                if (value == UiFont) return;
                uiFont = value;
                PlayerPrefs.SetString(Prefix + "uiFont", value);
                PlayerPrefs.Save();
                RaiseChanged();
            }
        }
        static string uiFont;

        /// <summary>Remake (a players' request): cargo the automatic tractor beams (attr 23's modes, tractorTargets' extra
        /// beams) leave floating, by Session.ItemRef; a salvage lock still takes it. Switched on the pause menu's Jettison page.</summary>
        public static bool TractorSkips(int item) => TractorSkipSet.Count > 0 && TractorSkipSet.Contains(Session.ItemRef(item));   // per crate per frame: no string when empty
        public static void SetTractorSkip(int item, bool skip)
        {
            var set = TractorSkipSet;
            if (!(skip ? set.Add(Session.ItemRef(item)) : set.Remove(Session.ItemRef(item)))) return;
            PlayerPrefs.SetString(Prefix + "tractorSkip", string.Join(" ", set));
            PlayerPrefs.Save();
        }
        static HashSet<string> TractorSkipSet => tractorSkip ??= new HashSet<string>(
            PlayerPrefs.GetString(Prefix + "tractorSkip", "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        static HashSet<string> tractorSkip;

        /// <summary>Remake: Options > Graphics "Interface width": the HUD and menus in a centred 16:9 or 21:9 band on a wider
        /// screen, or the full width (UiLayout.OptionInsets).</summary>
        public const int UiWidth16x9 = 0, UiWidth21x9 = 1, UiWidthFull = 2;
        public static int UiWidth { get => Mathf.Clamp(Mathf.RoundToInt(Get("uiWidth", UiWidth21x9)), UiWidth16x9, UiWidthFull); set => Set("uiWidth", Mathf.Clamp(value, UiWidth16x9, UiWidthFull)); }

        /// <summary>Remake: Options > Graphics "Screen edge margin", a percentage of the screen kept clear on every side (a TV
        /// that cuts its edges off); -1 = automatic, 5 % on a TV and none elsewhere (UiLayout.OptionInsets).</summary>
        public static float UiMarginPercent { get => Mathf.Clamp(Get("uiMargin", -1f), -1f, 10f); set => Set("uiMargin", Mathf.Clamp(value, -1f, 10f)); }

        /// <summary>Remake (2026-11-19, the user's request): Options > Graphics "Camera cutout", phones only: the device's
        /// own safe-area insets (the camera hole / notch / Dynamic Island, the home indicator) kept clear (the default,
        /// the behaviour since the iOS work), mirrored to the other side as well (Android insets only the cutout's side, so
        /// the HUD sat off centre), or ignored for the whole screen (SafeArea.Device). The edge margin and interface width
        /// options apply either way.</summary>
        public const int ScreenCutoutClear = 0, ScreenCutoutBothSides = 1, ScreenCutoutFull = 2;
        public static int ScreenCutout { get => Mathf.Clamp(Mathf.RoundToInt(Get("screenCutout", ScreenCutoutClear)), ScreenCutoutClear, ScreenCutoutFull); set => Set("screenCutout", Mathf.Clamp(value, ScreenCutoutClear, ScreenCutoutFull)); }

        /// <summary>Remake (#40): the story step at the bottom right (StoryStepLabel), for bug reports; off by default.</summary>
        public static bool ShowStoryStep { get => GetBool("showStoryStep", false); set => SetBool("showStoryStep", value); }

        public static int SystemMapAnimationSpeed
        {
            get { int speed = Mathf.RoundToInt(Get("systemMapAnimationSpeed", 1f)); return speed == 2 || speed == 4 ? speed : 1; }
            set => Set("systemMapAnimationSpeed", value == 2 || value == 4 ? value : 1);
        }

        /// <summary>Remake (players' request): the speedrun timer with splits (Speedrun, SpeedrunOverlay); a new game starts a run.</summary>
        public static bool SpeedrunTimer { get => GetBool("speedrunTimer", false); set => SetBool("speedrunTimer", value); }
        /// <summary>Remake: the speedrun splits at every story step instead of the chapters (SpeedrunRoute; from the next run).</summary>
        public static bool SpeedrunEverySplit { get => GetBool("speedrunSplits", false); set => SetBool("speedrunSplits", value); }
        /// <summary>Remake: a speedrun runs on through the add-ons to Supernova's end instead of ending with its campaign.</summary>
        public static bool SpeedrunAllCampaigns { get => GetBool("speedrunLength", false); set => SetBool("speedrunLength", value); }
        /// <summary>Remake: the speedrun's splits and personal best by the time without loading (LiveSplit's game time), not real time.</summary>
        public static bool SpeedrunGameTime { get => GetBool("speedrunTiming", false); set => SetBool("speedrunTiming", value); }
        /// <summary>Remake: what the speedrun's splits compare against (Speedrun.Comparisons' keys: "pb", "best", "last", "none",
        /// "attempt:&lt;id&gt;", "file:&lt;name&gt;.lss"). Read uncached: the overlay asks twice a second at most.</summary>
        public static string SpeedrunCompare
        {
            get => PlayerPrefs.GetString(Prefix + "speedrunCompare", "pb");
            set
            {
                value = string.IsNullOrEmpty(value) ? "pb" : value;
                if (value == SpeedrunCompare) return;
                PlayerPrefs.SetString(Prefix + "speedrunCompare", value);
                PlayerPrefs.Save();
                RaiseChanged();
            }
        }
        /// <summary>Remake: where the speedrun timer sits (FpsPosition's places), the top left by default.</summary>
        public static int SpeedrunPosition { get => Mathf.Clamp(Mathf.RoundToInt(Get("speedrunPosition", FpsTopLeft)), FpsTopLeft, FpsBottomRight); set => Set("speedrunPosition", Mathf.Clamp(value, FpsTopLeft, FpsBottomRight)); }
        /// <summary>Remake (desktop): the speedrun's start, splits and resets also sent to LiveSplit's TCP server (LiveSplitLink).</summary>
        public static bool SpeedrunLiveSplit { get => GetBool("speedrunLiveSplit", false); set => SetBool("speedrunLiveSplit", value); }

        /// <summary>Language code of Localization/text_{code}.json.</summary>
        public static string Language
        {
            get => PlayerPrefs.GetString(Prefix + "language", "en");
            set { PlayerPrefs.SetString(Prefix + "language", value); PlayerPrefs.Save(); RaiseChanged(); }
        }

        /// <summary>Remake: the voice language apart from the text: "auto" = German voices with the German text (the
        /// original's voice bank switch), else English; "en" / "de" fixed. Only English and German were recorded.</summary>
        public static string VoiceLanguage
        {
            get => PlayerPrefs.GetString(Prefix + "voiceLanguage", "auto");
            set { PlayerPrefs.SetString(Prefix + "voiceLanguage", value); PlayerPrefs.Save(); RaiseChanged(); }
        }

        /// <summary>Whether the German voice lines play (VoiceLanguage, "auto" follows the text language).</summary>
        public static bool GermanVoices => VoiceLanguage switch { "de" => true, "en" => false, _ => Language == "de" };

        // "Default settings" (497) by Options tab (OptionsCatalog.ResetPage): the keys of every option on it. A new option's
        // key goes in its tab's list. Not reset: the text language and the tilt calibration (taken on the device, not an
        // option); the Key bindings tab resets the bindings (GameControls), the in-game Difficulty and Debug tools rows are
        // the game's / Cheats' state.
        public static readonly string[] SoundKeys = { "masterVolume", "musicVolume", "sfxVolume", "voiceVolume", "eachWeaponSound", "challengeComboSounds", "medalSound", "muteInBackground",
            "musicTrack.battleLow", "musicTrack.battleMedium", "musicTrack.battleFull", "musicTrack.voidBattle", "musicTrack.specters1",
            "musicTrack.specters2", "musicTrack.wanted",
            "voiceChat", "voiceMode", "voiceChatVolume", "voiceMicVolume", "voiceSensitivity", "voiceMic", "voiceEffects", "voiceKeySounds", "voiceTalkingLabel" };
        public static readonly string[] GraphicsKeys =
        {
            "displayMode", "resolutionWidth", "resolutionHeight", "frameRate", "quality", "fireSmoke", "fog", "detailDistance", "textureFiltering", "renderScale", "upscaler", "upscalerQuality", "dlssPreset", "fsr4Lite", "frameGeneration", "frameGenerationProvider", "frameGenerationTarget", "reflex", "antiLag", "neuralRendering", "neuralRenderingIntensity", "neuralRenderingTone", "neuralRenderingStructure", "neuralRenderingSkin", "neuralRenderingQuality", "nisSharpness", "sharpening", "muzzleLights", "dynamicVibrance", "dynamicVibranceIntensity", "dynamicVibranceSaturation",
            "hdr", "hdrPaperWhite", "hdrDetectLimits", "hdrPeak", "hdrBlack", "hdrTonemapping", "hdrAcesPreset", "hdrRangeReduction", "hdrHueShift",
            "msaa", "postAa", "textureQuality", "brightness", "bloom", "bloomStyle", "bloomStrength", "hangarShadows", "lods", "hangarDof", "hangarRobots", "barRobots", "lensFlare", "liveSkies", "skyStyle", "nebulaClouds", "npcPlayerEngines", "rebuiltPlanets", "hdResources", "remasteredEffects", "fov",
            "cameraShake", "originalChaseCamera", "es2FreeFlightCamera", "uiWidth", "uiMargin", "screenCutout", "showFps", "fpsPosition", "gameCursor",
            "recordResolution", "recordFrameRate", "recordQuality", "recordSound", "recordInterface", "recordIndicator",
        };
        public static readonly string[] ControlsKeys =
        {
            "tiltSteering", "tiltSensitivity", "sensitivity", "keyAutofire", "levelPitch", "autoRoll", "boostToggle", "invertPitch", "invertYaw", "invertDrillY", "invertDrillX", "invertTurretY", "invertTurretX", "invertOrbitY", "invertOrbitX", "cockpitInCycle", "gyroSteering", "gyroSensitivity", "mouseSteering", "mouseDeadzone", "mouseSensitivity", "vrGrabControls", "haptics", "stickDeadzone", "touchLeftHeight", "touchRightHeight", "floatingTouchStick", "touchOpacity", "padGlyphs", "nintendoLayout",
        };
        public static readonly string[] CosmeticsKeys =
        {
            "cosmeticExperienceCustom", "launchCamera", "hangarFlights", "shopByCategory", "kaamoSpecialUiFeatures", "originalUi", "dyingCargoMarkers", "autoAdvanceDialogue", "animatedDialogue", "inputHints", "hintScale", "hudMode", "hudScale", "hudOpacity", "farShipMarkers", "markerDistance", "interstellarDistance", "systemMapAnimationSpeed", "autoJumpgate", "showPlayerLevel", "chatOnRadio",
        };
        public static readonly string[] GameplayKeys =
        {
            "gameplayExperienceCustom", "informerOriginalRule", "stationScale", "collisionDamage", "kaamoKeepsEquipment", "originalTargetLock", "keepEnemyLock", "modShipTraffic", "cloakLosesPursuers", "empBreaksCloak", "bombArming", "ownBlastDamage", "targetLead", "smarterNpcTargeting", "npcMissiles", "npcShields", "systemScaling", "npcDogfight", "es2Aiming", "es2NpcFlight", "smepFighterAi", "shipCollision", "preciseShipCollision", "playOnInConversations", "fastForwardCruise", "hostileAutopilotFastForward", "turretLeadAim", "remakeFreeLook", "flightStyle", "crewCargoDrop", "showStoryStep", "speedrunTimer", "speedrunSplits", "speedrunLength", "speedrunTiming", "speedrunCompare", "speedrunPosition", "speedrunLiveSplit", "randomEncounters",
        };
        public static readonly string[] LanguageKeys = { "voiceLanguage" };
        public static readonly string[] AccessibilityKeys = { "discordPresence", "uiScale", "uiTextScale", "uiFont", "highContrast", "reduceMotion", "colorblindMarkers", "cursorSize", "dialogueHighlights" };

        /// <summary>These options back to their defaults.</summary>
        public static void Reset(IEnumerable<string> keys)
        {
            bool hadStaged = false;
            foreach (var key in keys) hadStaged |= staged.Remove(key);   // a default restored is not waiting for Apply
            if (hadStaged) StagedChanged?.Invoke();
            foreach (var key in keys)
            {
                PlayerPrefs.DeleteKey(Prefix + key);
                cache.Remove(key);
                if (key == "uiFont") uiFont = null;
            }
            PlayerPrefs.Save();
            RaiseChanged();
        }

        /// <summary>Reset one experience scope and explicitly select its current Remake preset.</summary>
        public static int CurrentPresentationPreset
        {
            get
            {
                bool launch = GetBool("launchCamera", true);
                if (!AutoAdvanceDialogue) return -1;
                if (!launch && !AnimatedDialogue && !HangarFlights && SystemMapAnimationSpeed == 4) return 0;
                if (launch && AnimatedDialogue && HangarFlights && SystemMapAnimationSpeed == 1) return 1;
                return -1;
            }
        }

        public static void ApplyPresentationPreset(int choice)
        {
            if (choice < 0 || choice > 1) return;
            bool fancy = choice == 1;
            LaunchCamera = AnimatedDialogue = HangarFlights = fancy;
            AutoAdvanceDialogue = true;
            SystemMapAnimationSpeed = fancy ? 1 : 4;
        }

        public static void ResetExperienceToRemake(bool cosmetics)
        {
            Reset(cosmetics ? CosmeticsKeys : GameplayKeys);
            if (!cosmetics) DisableDefaultTools();
            ApplyScopedExperience(cosmetics, 1);
            if (cosmetics) ApplyPresentationPreset(1);
        }

        static void DisableDefaultTools()
        {
            SetQuiet("showStoryStep", 0f);
            SetQuiet("speedrunTimer", 0f);
            SetQuiet("speedrunLiveSplit", 0f);
            Cheats.Unlocked = false;
            Speedrun.Reset();
        }

        public static void ResetToDefaults()
        {
            GameHooks.ResetControls?.Invoke();
            var all = new List<string>();
            foreach (var group in new[] { SoundKeys, GraphicsKeys, ControlsKeys, GameplayKeys, CosmeticsKeys, AccessibilityKeys, LanguageKeys }) all.AddRange(group);
            Reset(all);
            DisableDefaultTools();
            ApplyScopedExperience(true, 1);
            ApplyPresentationPreset(1);
            ApplyScopedExperience(false, 1);
            Modding.ModGameOptions.ResetSettings();   // the mods' gameplay settings (gameoptions.json "setting")
        }

        // PlayerPrefs reads go through a cache: game code reads some options every frame.
        static readonly Dictionary<string, float> cache = new Dictionary<string, float>();

        /// <summary>Remake (the options' per-row reset, OptionControl): what 'read' (an option's getter) gives with every
        /// option at its default, each Get answering its fallback. False when 'read' reads no option at all (a row not
        /// kept in Settings, e.g. the photo panel's).</summary>
        public static bool TryDefault<T>(Func<T> read, out T value)
        {
            value = default;
            if (read == null) return false;
            defaultReads = 0;
            try { value = read(); return defaultReads > 0; }
            catch (Exception) { return false; }
            finally { defaultReads = -1; }
        }
        static int defaultReads = -1;   // >= 0 while TryDefault reads: the options read meanwhile

        // ---- staged options (the Graphics tab's Apply) ---------------------------------------------------------------
        // Remake (2026-11-20, the user's request): the Graphics tab's options wait for Apply. While an options screen is
        // open (BeginStaging) its Graphics rows read and write through ViewStaged (OptionsCatalog wraps their delegates):
        // inside it a Set goes to 'staged' and a Get answers from it, so the rows show what was picked and follow each
        // other (the upscaler's quality row with the upscaler), while everything else, the game and Bootstrap's appliers,
        // keeps reading the applied values. ApplyStaged writes them at once (one Changed); DiscardStaged drops them.
        // Changed's listeners always see the applied values, also when it is raised inside the view.
        static readonly Dictionary<string, float> staged = new Dictionary<string, float>();
        static int stagedView, appliedView;

        /// <summary>An options screen is open: its Graphics rows stage their changes.</summary>
        public static bool Staging { get; private set; }
        /// <summary>Changes wait for Apply.</summary>
        public static bool HasStaged => staged.Count > 0;
        /// <summary>The staged changes changed (a row, Apply, Discard).</summary>
        public static event Action StagedChanged;

        static bool StagedNow => stagedView > 0 && appliedView == 0;

        public static void BeginStaging() => Staging = true;

        /// <summary>The options screen closed: what was not applied is dropped.</summary>
        public static void EndStaging()
        {
            Staging = false;
            stagedView = 0;
            DiscardStaged();
        }

        /// <summary>These options are no longer waiting for Apply (something else set them for good meanwhile).</summary>
        public static void Unstage(params string[] keys)
        {
            bool had = false;
            foreach (var key in keys) had |= staged.Remove(key);
            if (had) StagedChanged?.Invoke();
        }

        public static void DiscardStaged()
        {
            if (staged.Count == 0) return;
            staged.Clear();
            StagedChanged?.Invoke();
        }

        /// <summary>Writes the staged changes, with one Changed.</summary>
        public static void ApplyStaged()
        {
            if (staged.Count == 0) return;
            var values = new List<KeyValuePair<string, float>>(staged);
            staged.Clear();
            foreach (var kv in values)
            {
                WriteQuiet(kv.Key, kv.Value);
                if (kv.Key != "cosmeticExperienceCustom" && Array.IndexOf(CosmeticsKeys, kv.Key) >= 0) WriteQuiet("cosmeticExperienceCustom", 1f);
                if (kv.Key != "gameplayExperienceCustom" && Array.IndexOf(GameplayKeys, kv.Key) >= 0) WriteQuiet("gameplayExperienceCustom", 1f);
            }
            PlayerPrefs.Save();
            StagedChanged?.Invoke();
            RaiseChanged();
        }

        /// <summary>Until disposed, options are read and written as staged (nothing without an open options screen).</summary>
        public static StagedScope ViewStaged() => new StagedScope(Staging, false);
        /// <summary>Until disposed, options are read as applied, inside ViewStaged too.</summary>
        public static StagedScope ViewApplied() => new StagedScope(true, true);

        public readonly struct StagedScope : IDisposable
        {
            readonly bool on, applied;
            public StagedScope(bool on, bool applied)
            {
                this.on = on;
                this.applied = applied;
                if (!on) return;
                if (applied) appliedView++; else stagedView++;
            }
            public void Dispose()
            {
                if (!on) return;
                if (applied) appliedView = Mathf.Max(0, appliedView - 1); else stagedView = Mathf.Max(0, stagedView - 1);
            }
        }

        static void Stage(string key, float value)
        {
            // Back at the applied value: nothing to apply for it (the cache holds what the rows read before the change).
            float applied = cache.TryGetValue(key, out var c) ? c : PlayerPrefs.GetFloat(Prefix + key, float.NaN);
            if (Mathf.Approximately(applied, value)) { if (!staged.Remove(key)) return; }
            else if (staged.TryGetValue(key, out var was) && Mathf.Approximately(was, value)) return;
            else staged[key] = value;
            StagedChanged?.Invoke();
        }

        static void RaiseChanged()
        {
            appliedView++;
            try { Changed?.Invoke(); }
            finally { appliedView--; }
        }

        static float Get(string key, float fallback)
        {
            if (defaultReads >= 0) { defaultReads++; return fallback; }
            if (stagedView > 0 && appliedView == 0 && staged.TryGetValue(key, out var pending)) return pending;
            if (cache.TryGetValue(key, out var v)) return v;
            v = PlayerPrefs.GetFloat(Prefix + key, fallback);
            cache[key] = v;
            return v;
        }

        static bool GetBool(string key, bool fallback) => Get(key, fallback ? 1f : 0f) > 0.5f;
        static void SetBool(string key, bool value) => Set(key, value ? 1f : 0f);

        static void SetQuiet(string key, float value)
        {
            if (StagedNow) { Stage(key, value); return; }
            WriteQuiet(key, value);
        }

        static void WriteQuiet(string key, float value)
        {
            PlayerPrefs.SetFloat(Prefix + key, value);
            cache[key] = value;
        }

        /// <summary>Remake (2026-11-27, #371: "Skies" EVERSPACE 2 style crashed a Realme phone, and every start after hung at
        /// the loading screen, the option out of reach): each start is marked until the main menu has been up a few seconds
        /// (StartupReached); a start that finds the mark of one that never got there puts the skies the menu's background
        /// builds back to the original's. True when it did.</summary>
        public static bool GuardStartup()
        {
            bool failed = PlayerPrefs.GetInt(Prefix + StartupKey, 0) == 1 && (SkyStyle != SkyOriginal || NebulaClouds);
            if (failed)
            {
                WriteQuiet("skyStyle", SkyOriginal);
                WriteQuiet("nebulaClouds", 0f);
                Debug.LogWarning("Settings: the last start never reached the main menu: Skies back to Original, Nebula clouds off");
            }
            PlayerPrefs.SetInt(Prefix + StartupKey, 1);
            PlayerPrefs.Save();
            return failed;
        }

        /// <summary>The main menu has been up a while: this start worked (GuardStartup).</summary>
        public static void StartupReached()
        {
            if (PlayerPrefs.GetInt(Prefix + StartupKey, 0) == 0) return;
            PlayerPrefs.SetInt(Prefix + StartupKey, 0);
            PlayerPrefs.Save();
        }

        const string StartupKey = "startupPending";

        /// <summary>The dev remote (UI.DevRemote): an option as stored under its key (NaN: never set, its default).</summary>
        public static float Raw(string key) => PlayerPrefs.HasKey(Prefix + key) ? PlayerPrefs.GetFloat(Prefix + key) : float.NaN;
        /// <summary>The dev remote: stores an option by its key, past the Graphics tab's staging, and tells the game.</summary>
        public static void SetRaw(string key, float value) { WriteQuiet(key, value); PlayerPrefs.Save(); RaiseChanged(); }

        static void Set(string key, float value, bool force = false)
        {
            if (StagedNow) { Stage(key, value); return; }
            if (!force && Mathf.Approximately(PlayerPrefs.GetFloat(Prefix + key, float.NaN), value)) return;
            SetQuiet(key, value);
            if (ExperiencePresets.Contains(true, key)) SetQuiet("cosmeticExperienceCustom", 1f);
            if (ExperiencePresets.Contains(false, key)) SetQuiet("gameplayExperienceCustom", 1f);
            PlayerPrefs.Save();
            RaiseChanged();
        }
    }
}

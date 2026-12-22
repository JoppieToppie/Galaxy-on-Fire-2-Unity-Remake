// SettingsGraphics.cs
// Settings: the graphics options and the graphics presets (part of the partial Settings; its fields are in Settings.cs).

using System;
using System.Collections.Generic;
using UnityEngine;
using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    public static partial class Settings
    {
        public static bool FoldAwareLayout { get => GetBool("foldAwareLayout", !Application.isMobilePlatform || IosDefaults); set => SetBool("foldAwareLayout", value); }
        public static bool AdaptToHeat { get => GetBool("adaptToHeat", IosDefaults); set => SetBool("adaptToHeat", value); }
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
        /// <summary>Remake (2026-11-20): who makes the generated frames where both can: 0 NVIDIA DLSS (default), 1 AMD FSR
        /// (FrameGeneration.UsesFsr; a start's choice, like turning frame generation on).</summary>
        public static int FrameGenerationProvider { get => Mathf.RoundToInt(Get("frameGenerationProvider", 0f)); set => Set("frameGenerationProvider", Mathf.Clamp(value, 0, 1)); }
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
        /// <summary>Remake (a Discord request, 2026-12-01): shots, missiles and explosions light what is near them
        /// (Flight.FxLights: the 8 nearest the camera at a time). Off by default.</summary>
        public static bool FxLights { get => GetBool("fxLights", false); set => SetBool("fxLights", value); }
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
        // The original's "Quality" option (504; texts 507-512: Low = smoke off, fog off, detail low; Medium = smoke off, fog
        // off, detail medium; High = everything on, the default, Globals::init options+0x28 = 1.0) split into its parts
        // (remake, the user's request 2026-10-23: it doubled the Graphics preset). A player who had set it keeps what it meant
        // (OldQuality) until they set the new options.

        /// <summary>Remake: the fire and smoke effects (ShipSmoke, ShipBurn, WreckBurn): damaged ships' smoke, the death burn,
        /// burning wrecks. The original's Quality Low / Medium turned them off.</summary>
        public static bool FireSmoke { get => GetBool("fireSmoke", OldQuality("fireSmoke", 1f) > 0.5f); set => SetBool("fireSmoke", value); }
        /// <summary>Remake (players' request, 2026-10-14): the player's own ship trails the NPCs' damage smoke and fire below a
        /// third of its hull (PlayerHealth); off = the original, where only NPCs smoke. Needs FireSmoke too.</summary>
        public static bool PlayerDamageSmoke { get => GetBool("playerDamageSmoke", false); set => SetBool("playerDamageSmoke", value); }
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
        /// <summary>URP's Bloom on the global volumes (the "Remake" bloom).</summary>
        public static bool Bloom => BloomStyle == BloomRemake || BloomStyle == BloomBoth;
        /// <summary>The original's bloom (ClassicBloomPass), alone or with the remake's.</summary>
        public static bool ClassicBloom => BloomStyle == BloomOriginal || BloomStyle == BloomBoth;
        /// <summary>Remake (a player's wish, 2026-10-18): the remake bloom's strength, a factor 0.25..2 on each scene
        /// volume's own intensity (Bootstrap.ApplyPostProcessing). The original's bloom is the original's: not scaled.</summary>
        public static float BloomStrength { get => Mathf.Clamp(Get("bloomStrength", 1f), 0.25f, 2f); set => Set("bloomStrength", Mathf.Clamp(value, 0.25f, 2f)); }
        /// <summary>Remake (players' request 2026-11, Discord "Motion blur fx setting": "shutter angle and sample count"):
        /// motion blur in play, URP's MotionBlur (camera and objects) on the scene volumes (Bootstrap.ApplyPostProcessing).
        /// The shutter angle in degrees of a frame: 0 = off (the default) .. 720; 180 = a film camera's.</summary>
        public static float ShutterAngle { get => Mathf.Clamp(Get("shutterAngle", 0f), 0f, 720f); set => Set("shutterAngle", Mathf.Clamp(value, 0f, 720f)); }
        /// <summary>The motion blur's samples per pixel: 0 = 4, 1 = 6 (default), 2 = 8 (URP's MotionBlurQuality Low..High).</summary>
        public static int MotionBlurSamples { get => Mathf.Clamp(Mathf.RoundToInt(Get("motionBlurSamples", 1f)), 0, 2); set => Set("motionBlurSamples", Mathf.Clamp(value, 0, 2)); }
        /// <summary>URP's intensity for the shutter angle: its gather spans 2 x intensity x a frame's travel (CameraMotionBlur
        /// .shader doubles the velocity and samples half of it each way), so 360 deg = 0.5 and its maximum 1 = 720 deg.</summary>
        public static float MotionBlurIntensity => ShutterAngle / 720f;
        /// <summary>The sun's lens flare in flight (LensFlareView).</summary>
        public static bool LensFlare { get => GetBool("lensFlare", Default("lensFlare", 1f) > 0.5f); set => SetBool("lensFlare", value); }
        /// <summary>Remake: a mod sky's live shader where it has one (systems.json skybox "chorus": Chorus's sky drawn as its
        /// game draws it, OrbitBuilder.SetChorusSky), else its baked panorama ("nebula"); from the next orbit. On from Medium up except on Android (#404).
        /// Unset, it follows the detail distance (off at Low's), so a desktop player on Low still matches the Low preset.</summary>
        public static bool LiveSkies
        {
            // (unset: worked out on each read, not cached, as the detail distance can change after it)
            get => defaultReads < 0 && (PlayerPrefs.HasKey(Prefix + "liveSkies") || StagedNow && staged.ContainsKey("liveSkies")) ? GetBool("liveSkies", true) : Default("liveSkies", DetailDistance > 0 ? 1f : 0f) > 0.5f;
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
        /// <summary>Enhanced and Combined: GoF2SkyHd's upscaled layers and sharp stars (OrbitBuilder.Enhance).</summary>
        public static bool EnhancedSkies => SkyStyle == SkyEnhanced || SkyStyle == SkyCombined;
        /// <summary>Remake (2026-11-14, the user: EVERSPACE 2's sky methods in the base game): clouds of gas round the orbit in its
        /// sky's colours, flown through with parallax (World.NebulaClouds, as ES2's local nebulae). Off by default: the original
        /// has none. From the next orbit.</summary>
        public static bool NebulaClouds { get => GetBool("nebulaClouds", false); set => SetBool("nebulaClouds", value); }
        /// <summary>Remake: the hangar ships' contact shadows (HangarShipShadow): 0 off, 1 only the player's own ship, 2 every
        /// ship (default). Off also drops the station camera's depth texture they read.</summary>
        public static int HangarShadows { get => Mathf.Clamp(Mathf.RoundToInt(Get("hangarShadows", Default("hangarShadows", HangarShadowsPlayer))), 0, 2); set => Set("hangarShadows", Mathf.Clamp(value, 0, 2)); }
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
            // #404: the live sky costs ~677 ms on older Adreno 740 drivers, even on High. Use the baked sky on
            // Android in every preset; the separate Live mod skies option remains available as an explicit choice.
            if (key == "liveSkies" && AndroidDefaults) return 0f;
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
        public static void OverrideAndroidDefaults(bool? android) { androidDefaultsOverride = android; cache.Clear(); }
        /// <summary>The iOS defaults: the Medium preset and 60 fps (2026-11-14, the user's "optimize the game for the iPhone
        /// Duo": High's 100 % render scale at 120 Hz on its 1878 x 2670 inner screen is five megapixels 120 times a second,
        /// heat and throttling; Apple's chips carry Medium's 80 % upscaled by MetalFX easily, so not Android's Low). Tests set the override.</summary>
        public static bool IosDefaults => iosDefaultsOverride ?? Application.platform == RuntimePlatform.IPhonePlayer;
        public static void OverrideIosDefaults(bool? ios) { iosDefaultsOverride = ios; cache.Clear(); }
        /// <summary>A preset option's default: the Low preset's value on Android, Medium's on iOS, else 'other'.</summary>
        static float Default(string key, float other)
        {
#if GOF2_STEAM_FRAME_VR
            // The Steam Frame build: Android's Low preset (FSR 1 included), but at FrameRenderScale and with MSAA 4x (in VR the
            // post anti-aliasing alone shimmers differently in each eye). Defaults only: the Graphics options change them.
            if (key == "renderScale") return FrameRenderScale;
            if (key == "msaa") return FrameMsaa;
            if (key == "textureQuality") return 1f;
#endif
            return AndroidDefaults ? PresetValue(PresetLow, key) : IosDefaults ? PresetValue(PresetMedium, key) : other;
        }
        /// <summary>The Steam Frame build's default render scale (FSR 1 upscales it) and MSAA (SteamFrameRuntime).</summary>
        public const float FrameRenderScale = 0.82f;
        public const int FrameMsaa = 4;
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
    }
}

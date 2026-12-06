using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CustomLoadingScreens
{
    [BepInPlugin("cjayride.CustomLoadingScreens", "Custom Loading Screens", "0.9.22")]
    public partial class BepInExPlugin : BaseUnityPlugin
    {
        private static BepInExPlugin context;
        public static ConfigEntry<bool> modEnabled;
        public static ConfigEntry<string> loadingText;
        public static ConfigEntry<bool> differentSpawnScreen;
        public static ConfigEntry<bool> differentSpawnTip;
        public static ConfigEntry<bool> showTipsOnLoadingScreen;
        public static ConfigEntry<bool> portalLoadingScreen;
        public static ConfigEntry<bool> removeVignette;
        public static ConfigEntry<Color> spawnColorMask;
        public static ConfigEntry<Color> loadingColorMask;
        public static ConfigEntry<Color> loadingTextColor;
        public static ConfigEntry<Color> tipTextColor;
        public static ConfigEntry<string> imagePath;
        public static ConfigEntry<string> tipsPath;

        public static List<string> loadingScreens = new List<string>();
        public static string[] loadingTips = new string[0];

        private static Sprite loadingSprite;
        private static Sprite loadingSprite2;
        private static string loadingTip;
        private static string loadingTip2;
        private static bool vignetteRemovedThisSession;
        private static bool portalLoadingActive;
        private static string lastPickedScreenPath;
        private static MethodInfo loadImageBytes;
        private static bool loadingRaiseActive;

        private const int MaxCachedSprites = 4;
        private static readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>(MaxCachedSprites);
        private static readonly Queue<string> spriteCacheOrder = new Queue<string>(MaxCachedSprites);

        private void Awake()
        {
            context = this;

            modEnabled = Config.Bind("General", "Enabled", true, "Enable this mod");
            differentSpawnScreen = Config.Bind("General", "DifferentSpawnScreen", true, "Use a different screen for the spawn part");
            differentSpawnTip = Config.Bind("General", "DifferentSpawnTip", true, "Use a different tip for the spawn part");
            spawnColorMask = Config.Bind("General", "SpawnColorMask", new Color(0.532f, 0.588f, 0.853f, 1f), "Change the color mask of the spawn screen (set last number to 0 to disable)");
            loadingColorMask = Config.Bind("General", "LoadingColorMask", Color.white, "Change the color mask of the initial loading screen (set to white to disable)");
            removeVignette = Config.Bind("General", "RemoveMask", true, "Remove dark edges for the spawn part");
            loadingText = Config.Bind("General", "LoadingText", "Loading...", "Custom Loading... text");
            loadingTextColor = Config.Bind("General", "LoadingTextColor", new Color(1, 0.641f, 0, 1), "Custom Loading... text color");
            tipTextColor = Config.Bind("General", "TipTextColor", Color.white, "Custom tip text color");
            showTipsOnLoadingScreen = Config.Bind("General", "ShowTipsOnLoadingScreen", true, "Show a tip on the initial loading overlay");
            portalLoadingScreen = Config.Bind("General", "PortalLoadingScreen", true, "Show the custom loading screen during portal teleports (controlled separately from the spawn screen). Set false to keep vanilla's portal travelling animation.");
            imagePath = Config.Bind("General", "PathToImagesFolder", "plugins\\cjayride-CustomLoadingScreens\\CustomLoadingScreens", "Path to image files. Example: config\\CustomLoadingScreens or plugins\\cjayride-CustomLoadingScreens\\CustomLoadingScreens");
            tipsPath = Config.Bind("General", "PathToTipsFolder", "plugins\\cjayride-CustomLoadingScreens\\CustomLoadingScreens", "Path to tips file. Example: config\\CustomLoadingScreens or plugins\\cjayride-CustomLoadingScreens\\CustomLoadingScreens");

            if (!modEnabled.Value)
                return;

            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;

            loadImageBytes = FindLoadImageMethod();
            if (loadImageBytes == null)
                Logger.LogError("Could not find ImageConversion.LoadImage(Texture2D, byte[]). Screens will not decode.");

            LoadCustomLoadingScreens();
            LoadTips();
            Logger.LogInfo("Loading images from " + GetImagesDirectory());
            Logger.LogInfo("Tips from " + GetTipsDirectory());
            Logger.LogInfo("Found " + loadingScreens.Count + " loading images and " + loadingTips.Length + " tips.");
            if (loadingScreens.Count > 0)
            {
                Sprite warmup = GetOrLoadSprite(loadingScreens[0]);
                if (warmup == null || warmup.texture == null)
                    Logger.LogWarning("Warmup decode failed for " + loadingScreens[0]);
            }

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), null);
        }

        private static MethodInfo FindLoadImageMethod()
        {
            MethodInfo[] methods = typeof(ImageConversion).GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name != "LoadImage")
                    continue;
                ParameterInfo[] p = methods[i].GetParameters();
                if (p.Length == 2 && p[0].ParameterType == typeof(Texture2D) && p[1].ParameterType == typeof(byte[]))
                    return methods[i];
            }
            return null;
        }

        private static string GetPluginDirectory()
        {
            return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        }

        private static string GetBepInExRoot()
        {
            string pluginDir = GetPluginDirectory();
            string pluginsRoot = Path.GetDirectoryName(pluginDir);
            if (string.Equals(Path.GetFileName(pluginDir), "plugins", StringComparison.OrdinalIgnoreCase))
                return pluginsRoot;
            return Path.GetDirectoryName(pluginsRoot);
        }

        private static bool IsImageFile(string file)
        {
            string name = Path.GetFileName(file);
            if (name.Equals("icon.png", StringComparison.OrdinalIgnoreCase))
                return false;
            string ext = Path.GetExtension(file);
            return ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
        }

        private static bool DirectoryHasImages(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                return false;
            try
            {
                string[] files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    if (IsImageFile(files[i]))
                        return true;
                }
            }
            catch (Exception ex)
            {
                context.Logger.LogWarning("Could not scan " + path + ": " + ex.Message);
            }
            return false;
        }

        private const string DefaultContentRelativePath = @"plugins\cjayride-CustomLoadingScreens\CustomLoadingScreens";

        private static string NormalizeRelativePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            return path.Trim().Replace('/', '\\').TrimEnd('\\');
        }

        private static bool IsConfigRelativePath(string configuredRelativePath)
        {
            string normalized = NormalizeRelativePath(configuredRelativePath);
            return normalized.StartsWith("config\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDefaultBundledContentPath(string configuredRelativePath)
        {
            return string.Equals(
                NormalizeRelativePath(configuredRelativePath),
                NormalizeRelativePath(DefaultContentRelativePath),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool ShouldPreferConfiguredDirectory(string configuredRelativePath, string configuredAbsolute)
        {
            if (DirectoryHasImages(configuredAbsolute))
                return true;
            if (!Directory.Exists(configuredAbsolute))
                return false;
            if (IsConfigRelativePath(configuredRelativePath))
                return true;
            return !IsDefaultBundledContentPath(configuredRelativePath);
        }

        private static string GetImagesDirectory()
        {
            string pluginDir = GetPluginDirectory();
            string besideDll = Path.Combine(pluginDir, "CustomLoadingScreens");
            string configured = Path.Combine(GetBepInExRoot(), imagePath.Value);

            if (ShouldPreferConfiguredDirectory(imagePath.Value, configured))
                return configured;

            if (DirectoryHasImages(besideDll))
                return besideDll;
            if (DirectoryHasImages(pluginDir))
                return pluginDir;
            if (Directory.Exists(configured))
                return configured;

            Directory.CreateDirectory(besideDll);
            return besideDll;
        }

        private static string GetTipsDirectory()
        {
            string pluginDir = GetPluginDirectory();
            string besideDll = Path.Combine(pluginDir, "CustomLoadingScreens");
            string configured = Path.Combine(GetBepInExRoot(), tipsPath.Value);
            string configuredTips = Path.Combine(configured, "tips.txt");

            if (File.Exists(configuredTips))
                return configured;
            if (ShouldPreferConfiguredDirectory(tipsPath.Value, configured))
                return configured;

            if (File.Exists(Path.Combine(besideDll, "tips.txt")))
                return besideDll;
            string besideTips = Path.Combine(pluginDir, "tips.txt");
            if (File.Exists(besideTips))
                return pluginDir;

            return GetImagesDirectory();
        }

        private void LoadTips()
        {
            string dir = GetTipsDirectory();
            string path = Path.Combine(dir, "tips.txt");

            if (!File.Exists(path))
            {
                File.WriteAllText(Path.Combine(dir, "tips.txt"), string.Empty);
                loadingTips = new string[0];
                return;
            }

            string[] lines = File.ReadAllLines(path);
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    count++;
            }

            if (count == 0)
            {
                loadingTips = new string[0];
                return;
            }

            string[] tips = new string[count];
            int n = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    tips[n++] = lines[i];
            }
            loadingTips = tips;
        }

        private static void LoadCustomLoadingScreens()
        {
            loadingScreens.Clear();
            string path = GetImagesDirectory();

            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
                context.Logger.LogWarning("No loading images found. Put png/jpg files in " + path);
                return;
            }

            string[] files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                if (IsImageFile(files[i]))
                    loadingScreens.Add(files[i]);
            }

            if (loadingScreens.Count == 0)
                context.Logger.LogWarning("No png/jpg loading images in " + path);
            else
                context.Logger.LogInfo("Using loading images from " + path);
        }

        private static Sprite GetRandomLoadingScreen(string excludePath = null)
        {
            int count = loadingScreens.Count;
            if (count == 0)
                return null;

            string path = loadingScreens[UnityEngine.Random.Range(0, count)];
            if (count > 1 && !string.IsNullOrEmpty(excludePath))
            {
                int guard = 0;
                while (string.Equals(path, excludePath, StringComparison.OrdinalIgnoreCase) && guard++ < 12)
                    path = loadingScreens[UnityEngine.Random.Range(0, count)];
            }

            lastPickedScreenPath = path;
            return GetOrLoadSprite(path);
        }

        private static bool TryLoadImage(Texture2D tex, byte[] imageData)
        {
            if (loadImageBytes == null)
                return false;
            try
            {
                object result = loadImageBytes.Invoke(null, new object[] { tex, imageData });
                return result is bool ok && ok;
            }
            catch (Exception ex)
            {
                context.Logger.LogWarning("LoadImage failed: " + ex.Message);
                return false;
            }
        }

        private static Sprite GetOrLoadSprite(string path)
        {
            Sprite cached;
            if (spriteCache.TryGetValue(path, out cached) && cached != null && cached.texture != null)
                return cached;

            byte[] imageData;
            try
            {
                imageData = File.ReadAllBytes(path);
            }
            catch (Exception ex)
            {
                context.Logger.LogWarning("Failed to read loading screen " + path + ": " + ex.Message);
                return null;
            }

            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.anisoLevel = 0;
            if (!TryLoadImage(tex, imageData))
            {
                UnityEngine.Object.Destroy(tex);
                context.Logger.LogWarning("Failed to decode loading screen " + path);
                return null;
            }

            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = "CLS_" + Path.GetFileName(path);

            while (spriteCache.Count >= MaxCachedSprites && spriteCacheOrder.Count > 0)
            {
                string oldest = spriteCacheOrder.Dequeue();
                Sprite old;
                if (spriteCache.TryGetValue(oldest, out old))
                {
                    spriteCache.Remove(oldest);
                    if (old != null && old != loadingSprite && old != loadingSprite2)
                    {
                        if (old.texture != null)
                            UnityEngine.Object.Destroy(old.texture);
                        UnityEngine.Object.Destroy(old);
                    }
                }
            }

            spriteCache[path] = sprite;
            spriteCacheOrder.Enqueue(path);
            return sprite;
        }

        private static void PickScreensAndTips()
        {
            vignetteRemovedThisSession = false;
            if (loadingScreens.Count == 0)
                LoadCustomLoadingScreens();

            loadingSprite = GetRandomLoadingScreen();
            loadingSprite2 = differentSpawnScreen.Value ? GetRandomLoadingScreen() : loadingSprite;
            if (loadingSprite == null || loadingSprite.texture == null)
                context.Logger.LogWarning("PickScreensAndTips: no loading sprite (check png/jpg decode).");

            if (loadingTips.Length > 0)
            {
                loadingTip = loadingTips[UnityEngine.Random.Range(0, loadingTips.Length)];
                loadingTip2 = differentSpawnTip.Value
                    ? loadingTips[UnityEngine.Random.Range(0, loadingTips.Length)]
                    : loadingTip;
            }
            else
            {
                loadingTip = null;
                loadingTip2 = null;
            }
        }

        private static bool IsHudLoadingVisible(Hud hud)
        {
            if (hud == null)
                return false;
            if (hud.m_loadingScreen != null && hud.m_loadingScreen.gameObject.activeInHierarchy && hud.m_loadingScreen.alpha > 0.05f)
                return true;
            return hud.m_loadingImage != null && hud.m_loadingImage.isActiveAndEnabled;
        }

        private static void ApplyToLoadingImage(Image image, Sprite sprite, Color color, bool preserveAspect, bool bringToFront)
        {
            if (image == null || sprite == null)
                return;
            // v0.9.10: enabling the Image component is NOT enough - the probe proved
            // chain=NOT-inHierarchy during portal trips: the image's own GameObject is switched
            // off (vanilla never touches m_loadingImage), so the sprite sat on a disabled object
            // and nothing rendered over the black screen. Activate the object, then the component.
            if (!image.gameObject.activeSelf)
                image.gameObject.SetActive(true);
            image.sprite = sprite;
            image.color = color;
            image.type = Image.Type.Simple;
            image.preserveAspect = preserveAspect;
            image.enabled = true;
            // v0.9.19: do NOT SetAsLastSibling on Hud.m_loadingImage. The tip lives as a sibling
            // under Loading; last-sibling on the image paints the full-screen sprite OVER the
            // Norse tip every frame (0.9.18 raised the tip, then this undid it). FejdStartup Bkg
            // clones still want bringToFront so they sit above the vanilla background.
            if (bringToFront)
                image.transform.SetAsLastSibling();
        }

        private static bool ShouldUsePortalLoadingScreen(Player player)
        {
            // v0.9.11: PortalLoadingScreen knob - portal trips are controlled separately from the
            // spawn screen. Off = vanilla's travelling animation, untouched (our force-raise of
            // the loading group only ever runs while this returns true).
            if (!portalLoadingScreen.Value)
                return false;
            if (player == null || player.IsDead() || player.IsSleeping() || !player.IsTeleporting())
                return false;
            Game game = Game.instance;
            return game == null || !game.IsShuttingDown();
        }

        private static void OnPortalTeleportStarted()
        {
            // Always pick a new portal image (not the one from the last trip). DifferentSpawnScreen
            // only means spawn/login can differ from each other; portal trips should rotate.
            loadingSprite2 = GetRandomLoadingScreen(lastPickedScreenPath);
            if (differentSpawnTip.Value && loadingTips.Length > 0)
                loadingTip2 = loadingTips[UnityEngine.Random.Range(0, loadingTips.Length)];
            vignetteRemovedThisSession = false;
        }

        // v0.9.14: the 0.9.13 probe caught the truth. Unity stores canvas sortingOrder as an
        // int16: assigning 100000 WRAPPED to -31072, so the loading screen went BELOW everything
        // ("most of my UI is visible"). The probe also proved the XP card (SeneaLHudLayout_SlotXp,
        // order 401) and everything else in the HUD canvas paint above the loading panel, because
        // the panel is a LOW sibling of the HUD root - a canvas renders depth-first, and moving
        // the panel last one level up (the panel's own parent) never beat the hudroot/hotbar
        // branch. Two changes: clamp the raise to the legal int16 max (32767), and REPARENT the
        // loading panel to the canvas root as the LAST child for the duration of the screen, so
        // the depth-first walk paints it after every HUD element. Restored to its original parent
        // + index on the exit edge. Edges only, FPS-safe; HudLayout hides the XP card while the
        // root is raised (its nested canvas follows the root's order).
        private const int LoadingTopOrder = 32767;
        private static Canvas raisedCanvas;
        private static int raisedCanvasOriginalOrder;
        private static Transform raisedGroupParent;
        private static int raisedGroupIndex = -1;

        private static void RaiseLoadingScreen(CanvasGroup group)
        {
            if (group == null)
                return;
            try
            {
                Canvas root = group.GetComponentInParent<Canvas>();
                if (root == null)
                    return;
                root = root.rootCanvas;
                if (raisedCanvas == root)
                    return;
                if (raisedCanvas != null)
                    RestoreCanvasOrder();
                raisedCanvas = root;
                raisedCanvasOriginalOrder = root.sortingOrder;
                root.sortingOrder = LoadingTopOrder;
                if (group.transform.parent != root.transform)
                {
                    raisedGroupParent = group.transform.parent;
                    raisedGroupIndex = group.transform.GetSiblingIndex();
                    group.transform.SetParent(root.transform, false);
                }
                group.transform.SetAsLastSibling();
            }
            catch (Exception e)
            {
                context.Logger.LogWarning("RaiseLoadingScreen: " + e.Message);
            }
        }

        private static void RestoreCanvasOrder()
        {
            try
            {
                if (raisedCanvas != null)
                    raisedCanvas.sortingOrder = raisedCanvasOriginalOrder;
            }
            catch
            {
            }
            raisedCanvas = null;
        }

        private static void RestorePanelParent(CanvasGroup group)
        {
            try
            {
                if (group != null && raisedGroupParent != null && raisedGroupIndex >= 0)
                {
                    group.transform.SetParent(raisedGroupParent, false);
                    group.transform.SetSiblingIndex(raisedGroupIndex);
                }
            }
            catch
            {
            }
            raisedGroupParent = null;
            raisedGroupIndex = -1;
        }

        private static void LowerLoadingScreen(CanvasGroup group)
        {
            RestoreCanvasOrder();
            RestorePanelParent(group);
        }

        // v0.9.18: the custom full-screen image and the tip label live under the same canvas
        // branch. A canvas paints in a depth-first sibling walk, so when the image's branch is
        // walked after the tip's, the full-screen sprite paints OVER the tip text - the label is
        // active, enabled, colored, and covered (user: no tips on portal screens). Once per trip
        // start: find the deepest common ancestor of tip + image, then move the tip's chain last
        // at every level beneath it, so the walk paints the tip after the image. Edges only.
        private static void RaiseTipAboveImage(Hud hud)
        {
            if (hud == null || hud.m_loadingTip == null || hud.m_loadingImage == null)
                return;
            try
            {
                var tipChain = new List<Transform>();
                for (Transform t = hud.m_loadingTip.transform; t != null; t = t.parent)
                    tipChain.Add(t);
                int idx = -1;
                for (Transform t = hud.m_loadingImage.transform; t != null; t = t.parent)
                {
                    idx = tipChain.IndexOf(t);
                    if (idx >= 0)
                        break;
                }
                if (idx <= 0)
                    return;
                for (int i = 0; i < idx; i++)
                {
                    Transform node = tipChain[i];
                    if (node.parent == null)
                        continue;
                    if (node.GetSiblingIndex() == node.parent.childCount - 1)
                        continue;
                    node.SetAsLastSibling();
                }
            }
            catch (Exception e)
            {
                context.Logger.LogWarning("RaiseTipAboveImage: " + e.Message);
            }
        }

        private static void ShowSpawnStyleLoadingPanel(Hud hud)
        {
            if (hud.m_sleepingProgress != null)
                hud.m_sleepingProgress.SetActive(false);
            if (hud.m_teleportingProgress != null)
                hud.m_teleportingProgress.SetActive(false);
            if (hud.m_loadingProgress != null)
                hud.m_loadingProgress.SetActive(true);

            // v0.9.8: enabling the panel is NOT enough. The panel lives inside m_loadingScreen, a
            // CanvasGroup that vanilla fades IN only for the initial load / respawn and fades back
            // toward alpha 0 every frame of UpdateBlackScreen. During a portal the group stays at
            // alpha 0, so the enabled panel + custom sprite under it are invisible - the user saw
            // the world (character hanging mid-air at the portal) instead of the loading screen.
            // Raise the group every frame while the portal trip lasts: this postfix runs AFTER
            // vanilla's per-frame fade, so alpha=1 wins; the world is fully covered, matching the
            // spawn screen. Keep it click-through.
            CanvasGroup group = hud.m_loadingScreen;
            if (group != null)
            {
                if (!group.gameObject.activeSelf)
                    group.gameObject.SetActive(true);
                group.alpha = 1f;
                group.interactable = false;
                group.blocksRaycasts = false;
            }

            // v0.9.10: same for the image object itself: SetActive(true) every frame of the trip
            // (someone may switch it off; ApplyToLoadingImage only runs on sprite change).
            if (hud.m_loadingImage != null && !hud.m_loadingImage.gameObject.activeSelf)
                hud.m_loadingImage.gameObject.SetActive(true);

            // v0.9.17: the tip probe caught it. The label is enabled WITH our text on it, but its
            // ancestor GameObject "Loading" is DISABLED during a portal trip (vanilla enables that
            // branch in SetupLoadScreen, the spawn/respawn path - probe: "chain self:True
            // <Loading>False"). Enabling the label alone can never show it: a parent is off.
            // Activate the tip's disabled ancestors up to the canvas root, per trip frame - the
            // same activation vanilla does on spawn. ~4 cheap activeSelf checks per frame, ONLY
            // while a trip lasts: FPS-safe.
            if (hud.m_loadingTip != null)
            {
                Transform t = hud.m_loadingTip.transform;
                int guard = 0;
                while (t != null && guard++ < 10)
                {
                    if (!t.gameObject.activeSelf)
                        t.gameObject.SetActive(true);
                    if (t.GetComponent<Canvas>() != null)
                        break;
                    t = t.parent;
                }
            }
        }

        private static void HideSpawnStyleLoadingPanel(Hud hud)
        {
            // The portal trip ended: hand the screen back. We forced alpha=1 every frame while
            // teleporting; vanilla's own else-branch (player no longer teleporting) fades the
            // group alpha toward 0 from wherever it is, so do NOT zero alpha here - that would
            // cut to the world instantly. Only undo the panel we forced on.
            if (hud.m_loadingProgress != null)
                hud.m_loadingProgress.SetActive(false);
        }

        private static void ApplySpawnLoadingScreen(Hud hud, Sprite sprite)
        {
            if (hud == null || sprite == null)
                return;

            ApplyToLoadingImage(hud.m_loadingImage, sprite, spawnColorMask.Value, true, false);

            if (hud.m_loadingTip != null && loadingTips.Length > 0)
            {
                if (!hud.m_loadingTip.gameObject.activeSelf)
                    hud.m_loadingTip.gameObject.SetActive(true);
                hud.m_loadingTip.enabled = true;
                hud.m_loadingTip.raycastTarget = false;
                hud.m_loadingTip.text = differentSpawnTip.Value ? loadingTip2 : loadingTip;
                hud.m_loadingTip.color = tipTextColor.Value;
            }

            // After the image is applied (and no longer moved last), keep the tip's branch last
            // so the full-screen sprite cannot cover the Norse tip at the bottom.
            RaiseTipAboveImage(hud);

            if (!vignetteRemovedThisSession && removeVignette.Value && hud.m_loadingProgress != null)
            {
                Transform progress = hud.m_loadingProgress.transform;
                DisableChild(progress, "TopFade");
                DisableChild(progress, "BottomFade");
                DisableChild(progress, "text_darken");
                vignetteRemovedThisSession = true;
            }
        }

        private static void DisableChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                child.gameObject.SetActive(false);
        }

        [HarmonyPatch(typeof(FejdStartup), "LoadMainScene")]
        public static class LoadMainScene_Patch
        {
            public static void Prefix(FejdStartup __instance)
            {
                PickScreensAndTips();

                if (__instance == null || __instance.m_loading == null || loadingSprite == null)
                    return;

                Transform bkg = __instance.m_loading.transform.Find("Bkg");
                if (bkg == null)
                {
                    context.Logger.LogWarning("FejdStartup.m_loading has no Bkg child.");
                    return;
                }

                Image src = bkg.GetComponent<Image>();
                if (src == null)
                    return;

                Image image = Instantiate(src, __instance.m_loading.transform);
                ApplyToLoadingImage(image, loadingSprite, loadingColorMask.Value, true, true);
            }
        }

        [HarmonyPriority(Priority.First)]
        [HarmonyPatch(typeof(ZNet), "RPC_ClientHandshake")]
        public static class ZNet_RPC_ClientHandshake_Patch
        {
            public static void Prefix(ZNet __instance)
            {
                if (__instance == null || __instance.IsServer())
                    return;

                if (loadingSprite == null)
                    PickScreensAndTips();

                Hud hud = Hud.instance;
                if (hud == null || loadingSprite == null)
                    return;

                ApplyToLoadingImage(hud.m_loadingImage, loadingSprite, loadingColorMask.Value, true, false);

                if (!showTipsOnLoadingScreen.Value || loadingTips.Length == 0 || string.IsNullOrEmpty(loadingTip) || hud.m_loadingTip == null)
                    return;

                hud.m_loadingTip.text = loadingTip;
                hud.m_loadingTip.color = tipTextColor.Value;
            }
        }

        [HarmonyPatch(typeof(Hud), "UpdateBlackScreen")]
        public static class UpdateBlackScreen_Patch
        {
            public static void Prefix(Hud __instance, bool ___m_haveSetupLoadScreen, ref bool __state)
            {
                __state = !___m_haveSetupLoadScreen;
            }

            public static void Postfix(Hud __instance, Player player, bool ___m_haveSetupLoadScreen, bool __state)
            {
                if (__instance == null)
                    return;

                if (loadingSprite == null)
                    PickScreensAndTips();

                bool portalLoading = ShouldUsePortalLoadingScreen(player);
                if (portalLoading && !portalLoadingActive)
                    OnPortalTeleportStarted();
                bool portalLoadingWasActive = portalLoadingActive;
                portalLoadingActive = portalLoading;

                // v0.9.8: the frame the portal trip ends, undo the forced panel (before any
                // early-out), so the arrival fade is vanilla's own again.
                if (!portalLoading && portalLoadingWasActive)
                {
                    HideSpawnStyleLoadingPanel(__instance);
                }

                Sprite sprite = (portalLoading || differentSpawnScreen.Value) ? (loadingSprite2 != null ? loadingSprite2 : loadingSprite) : loadingSprite;

                bool setupMoment = __state && ___m_haveSetupLoadScreen;
                bool loadingVisible = IsHudLoadingVisible(__instance);

                // v0.9.13: while ANY loading screen shows (portal, spawn, respawn), it must paint
                // over every other UI - the XP card and status squares in the same HUD canvas,
                // SeneaL UI/CompactStatusSquares on their own canvases. The nested-canvas override
                // from 0.9.12 is GONE: Unity ignores a nested canvas's overrideSorting under a
                // Screen Space - Overlay parent (the HUD canvas is), and the extra Canvas broke
                // the image's own rendering (login screen: no image, world objects visible).
                // Enter edge: move the loading node last in its parent (beats same-canvas
                // siblings) and raise the ROOT canvas's sortingOrder, which overlay canvases DO
                // honor, above every mod canvas. Exit edge: restore the exact order.
                // The gate is the group's real alpha - NOT IsHudLoadingVisible: since v0.9.10 the
                // loading image object stays enabled after a trip, and raising on that flag would
                // pin the whole HUD canvas on top of the inventory forever. Edges only: FPS-safe.
                // v0.9.15: the raise is for ONE scenario - an in-game PORTAL TRIP (the XP card +
                // status squares report). v0.9.14 also fired it on setupMoment / group alpha, which
                // is TRUE during the menu's world-load (the server-password screen): the black
                // loading panel got raised over the login UI and the screen went solid black
                // (user report). CanvasGroup alpha/activeSelf are NOT reliable "in game" signals,
                // and setupMoment happens in the menu. So the raise is gated on portalLoading
                // ONLY: true exactly when a local player exists and is teleporting - never in the
                // menu. Spawn/respawn screens keep vanilla layering (nothing to cover there).
                bool screenUp = portalLoading;
                if (screenUp && !loadingRaiseActive)
                {
                    loadingRaiseActive = true;
                    RaiseLoadingScreen(__instance.m_loadingScreen);
                }
                else if (!screenUp && loadingRaiseActive)
                {
                    loadingRaiseActive = false;
                    LowerLoadingScreen(__instance.m_loadingScreen);
                }

                if (sprite == null)
                    return;

                if (!setupMoment && !loadingVisible && !portalLoading)
                    return;

                if (portalLoading)
                    ShowSpawnStyleLoadingPanel(__instance);

                if (__instance.m_loadingImage != null && __instance.m_loadingImage.sprite != sprite)
                    ApplySpawnLoadingScreen(__instance, sprite);
                else if (setupMoment || portalLoading)
                    ApplySpawnLoadingScreen(__instance, sprite);
            }
        }
    }
}

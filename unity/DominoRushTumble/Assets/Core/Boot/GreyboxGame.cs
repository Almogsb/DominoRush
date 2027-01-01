using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Analytics;
using DominoRush.Core.Audio;
using DominoRush.Core.Config;
using DominoRush.Core.Save;
using DominoRush.Core.State;
using DominoRush.Features.Kingdom;
using DominoRush.Features.Raid;
using DominoRush.Features.Tumble;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DominoRush.Core.Boot
{
    [DefaultExecutionOrder(-100)]
    public sealed partial class GreyboxGame : MonoBehaviour
    {
        public TumbleConfig Config { get; private set; }
        public PrototypeSession Session { get; private set; }
        public GreyboxWorld World { get; private set; }
        public static bool RealisticLook = true;
        private static int shotStep = -1;
        public CameraRig Rig { get; private set; }
        public AudioDirector AudioDirector { get; private set; }
        public TumblePresentationDirector Director { get; private set; }
        public GreyboxHud Hud { get; private set; }
        public BuildModeController BuildMode { get; private set; }
        public LocalSaveStore SaveStore { get; private set; }
        public FtueTimeline Ftue { get; } = new FtueTimeline();
        public Camera MainCamera { get; private set; }
        public static string SaveDirectoryOverride; // tests only: keeps them away from the player's save
        public string SelectedLane { get; private set; } = LaneIds.Fortune;
        public bool Busy { get; private set; }
        public bool BusyCompleted { get; private set; }
        public string Banner { get; private set; } = string.Empty;
        public string ErrorMessage { get; private set; }
        public string SaveWarning { get; private set; }
        public string LastOutcomeText { get; private set; } = string.Empty;
        public string PromptKind { get; private set; }
        public TumbleResult PromptResult { get; private set; }
        public bool ShowRaid { get; set; }
        public bool ShowAlbum { get; set; }
        public bool ShowEvents { get; set; }
        public bool ShowSettings { get; set; }
        public bool ShowDev { get; set; }
        public bool ShowInviteTeaser { get; private set; }
        public bool ShowFtueOverlay { get; private set; }
        private string ftueAcknowledgedStage;
        private readonly System.Collections.Generic.List<Vector3> cloudHomes = new System.Collections.Generic.List<Vector3>();
        private readonly System.Collections.Generic.List<Vector3> butterflyHomes = new System.Collections.Generic.List<Vector3>();
        private readonly System.Collections.Generic.List<Vector3> floaterHomes = new System.Collections.Generic.List<Vector3>();
        private readonly System.Collections.Generic.List<Vector3> smokeHomes = new System.Collections.Generic.List<Vector3>();
        public string FtueStageKey { get; private set; }
        public string FtueStageTitle { get; private set; }
        public string FtueStageBubble { get; private set; }
        public bool ShowWorldMap { get; set; }
        public float BannerTime { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<GreyboxGame>() != null) return;
            // The Unity test runner's scene: tests create the game themselves, after choosing a temporary save folder.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("InitTestScene", StringComparison.Ordinal)) return;
            var go = new GameObject("DominoRushGreybox");
            go.AddComponent<GreyboxGame>();
        }

        // "Try again" on the error screen: the bootstrap above runs once per launch, so a reloaded scene needs its own.
        public static void Reload()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += BootstrapAfterReload;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        private static void BootstrapAfterReload(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= BootstrapAfterReload;
            Bootstrap();
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.orientation = ScreenOrientation.Portrait;
            try
            {
                Config = TumbleConfigLoader.Load();
            }
            catch (Exception error)
            {
                ErrorMessage = error.Message;
                SetupErrorCamera();
                Hud = gameObject.AddComponent<GreyboxHud>();
                Hud.Configure(this);
                return;
            }

            if (Application.isBatchMode) { AudioDirector.Silent = true; AudioListener.volume = 0f; }
            SetupScene();
            CreateSession();
            Hud = gameObject.AddComponent<GreyboxHud>();
            Hud.Configure(this);
            BuildMode = gameObject.AddComponent<BuildModeController>();
            BuildMode.Configure(this);
            TryStartScreenshotMode();
        }

        private void TryStartScreenshotMode()
        {
            string shotPath = null;
            string shotSheet = null;
            string shotTour = null;
            string robot = null;
            var robotSeed = 1;
            var robotSeconds = 60f;
            var robotSkill = 0.6f;
            var shotPush = false;
            var delay = 3f;
            var shotBuildLevel = null as string;
            var shotBuildAuto = false;
            var shotBuildTopple = false;
            var shotBuildSelect = false;
            var shotBuildCodex = false;
            var shotWorld = -1;
            shotPushWait = 2.8f;
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] == "-shotPath" && i + 1 < args.Length) shotPath = args[i + 1];
                else if (args[i] == "-shotSheet" && i + 1 < args.Length) shotSheet = args[i + 1];
                else if (args[i] == "-shotTour" && i + 1 < args.Length) shotTour = args[i + 1];
                else if (args[i] == "-robot" && i + 1 < args.Length) robot = args[i + 1];
                else if (args[i] == "-robotSeed" && i + 1 < args.Length) int.TryParse(args[i + 1], out robotSeed);
                else if (args[i] == "-robotSeconds" && i + 1 < args.Length) float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out robotSeconds);
                else if (args[i] == "-robotSkill" && i + 1 < args.Length) float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out robotSkill);
                else if (args[i] == "-shotScale" && i + 1 < args.Length) int.TryParse(args[i + 1], out shotScale);
                else if (args[i] == "-shotPart" && i + 1 < args.Length) int.TryParse(args[i + 1], out shotPart);
                else if (args[i] == "-shotReducedMotion") AccessibilitySettings.ReducedMotion = true;
                else if (args[i] == "-shotPush") shotPush = true;
                else if (args[i] == "-shotPhone")
                {
                    // Draw with the phone settings (Mobile_RPAsset), so LogRenderCost counts what a phone would draw.
                    var pipeline = (UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                    pipeline.shadowCascadeCount = 1;
                    pipeline.supportsCameraDepthTexture = false;
                    pipeline.supportsCameraOpaqueTexture = false;
                }
                else if (args[i] == "-shotHighContrast") AccessibilitySettings.HighContrast = true;
                else if (args[i] == "-shotTextSize" && i + 1 < args.Length) { int step; if (int.TryParse(args[i + 1], out step)) AccessibilitySettings.TextSizeStep = step; }
                else if (args[i] == "-shotBuildSelect") shotBuildSelect = true;
                else if (args[i] == "-shotBuildLevel" && i + 1 < args.Length) shotBuildLevel = args[i + 1];
                else if (args[i] == "-shotBuildAuto") shotBuildAuto = true;
                else if (args[i] == "-shotBuildTopple") shotBuildTopple = true;
                else if (args[i] == "-shotBuildCodex") shotBuildCodex = true;
                else if (args[i] == "-shotWorld" && i + 1 < args.Length) int.TryParse(args[i + 1], out shotWorld);
                else if (args[i] == "-shotDelay" && i + 1 < args.Length) float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out delay);
                else if (args[i] == "-shotPushWait" && i + 1 < args.Length) float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out shotPushWait);
                else if (args[i] == "-shotWidth" && i + 1 < args.Length) int.TryParse(args[i + 1], out shotWidth);
                else if (args[i] == "-shotHeight" && i + 1 < args.Length) int.TryParse(args[i + 1], out shotHeight);
            }

            if (!string.IsNullOrEmpty(robot))
            {
                AudioDirector.Silent = true;
                AudioListener.volume = 0f;
                Application.runInBackground = true;
                StartCoroutine(RobotRoutine(robot, robotSeed, robotSeconds, robotSkill));
                return;
            }

            if (!string.IsNullOrEmpty(shotTour))
            {
                AudioDirector.Silent = true;
                AudioListener.volume = 0f;
                Application.runInBackground = true; // several shapes are photographed side by side
                StartCoroutine(ShotTourRoutine(shotTour));
                return;
            }

            if (string.IsNullOrEmpty(shotPath)) return;
            AudioDirector.Silent = true; // screenshot runs are automated: keep them silent
            Application.runInBackground = true; // a window that never got the focus would wait for it forever
            AudioListener.volume = 0f;
            SetPersistenceEnabled(false); // and never write the player's save
            StartCoroutine(ScreenshotRoutine(shotPath, shotSheet, shotPush, delay, shotBuildSelect, shotBuildLevel, shotBuildAuto, shotBuildTopple, shotBuildCodex, shotWorld));
        }

        private float shotPushWait = 2.8f;
        private int shotScale = 1;
        private int shotPart;
        private int shotWidth;
        private int shotHeight;

        // Off-screen portrait capture: renders the world camera and every overlay canvas into a
        // RenderTexture at the requested resolution, independent of the desktop size.
        private IEnumerator CaptureToTexture(string shotPath, int width, int height)
        {
            var source = MainCamera != null ? MainCamera : Camera.main;
            if (source == null)
            {
                CaptureScreenshotViaReflection(shotPath);
                yield break;
            }

            var previousTarget = source.targetTexture;
            // sRGB like the screen: an HDR target holds linear values, which came out far too dark in the file.
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 1;
            rt.Create();
            source.targetTexture = rt;

            // World pass with the main camera (post-processing on), matching the live look.
            Canvas.ForceUpdateCanvases();
            yield return new WaitForEndOfFrame();
            source.Render();

            // UI overlay pass: a dedicated camera draws the overlay canvases on top of the same
            // target without post-processing, like the screen-space overlay does in play.
            var uiCamGo = new GameObject("ShotUiCamera");
            var uiCam = uiCamGo.AddComponent<Camera>();
            uiCam.CopyFrom(source);
            uiCam.targetTexture = rt;
            uiCam.depth = source.depth + 10f;
            uiCam.clearFlags = CameraClearFlags.Depth;
            uiCam.cullingMask = 0;
            uiCam.allowHDR = false;
            uiCam.allowMSAA = false;
            var uiData = uiCam.GetUniversalAdditionalCameraData();
            if (uiData != null)
            {
                uiData.renderPostProcessing = false;
                uiData.antialiasing = AntialiasingMode.None;
                uiData.renderShadows = false;
            }

            var canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var switched = new List<Canvas>();
            foreach (var canvas in canvases)
            {
                if (canvas == null || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                uiCam.cullingMask |= 1 << canvas.gameObject.layer;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = uiCam;
                canvas.planeDistance = 1f;
                switched.Add(canvas);
            }

            // The canvases share the world's layer, and a second camera clears the picture. So the world is hidden and its
            // finished picture hangs behind the menus.
            var backdrop = new GameObject("ShotBackdrop", typeof(Canvas), typeof(UnityEngine.UI.RawImage));
            var backdropCanvas = backdrop.GetComponent<Canvas>();
            backdropCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            backdropCanvas.worldCamera = uiCam;
            backdropCanvas.planeDistance = 2f;
            backdropCanvas.sortingOrder = -1000;
            uiCam.cullingMask |= 1;
            backdrop.GetComponent<UnityEngine.UI.RawImage>().texture = rt;
            var final = new RenderTexture(rt.descriptor);
            uiCam.targetTexture = final;
            if (World != null && World.root != null) World.root.gameObject.SetActive(false);
            Canvas.ForceUpdateCanvases();
            uiCam.Render();
            if (World != null && World.root != null) World.root.gameObject.SetActive(true);
            Destroy(backdrop);

            var previous = RenderTexture.active;
            RenderTexture.active = final;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            var directory = Path.GetDirectoryName(shotPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
            var png = EncodePngViaReflection(texture);
            if (png != null && png.Length > 0) File.WriteAllBytes(shotPath, png);
            Debug.Log("GameLauncher: screenshot rendered " + width + "x" + height + " -> " + shotPath);

            foreach (var canvas in switched)
            {
                if (canvas == null) continue;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }

            uiCam.targetTexture = null;
            Destroy(uiCamGo);
            source.targetTexture = previousTarget;
            Destroy(texture);
            final.Release();
            Destroy(final);
            rt.Release();
            Destroy(rt);
        }

        private static byte[] EncodePngViaReflection(Texture2D texture)
        {
            try
            {
                var conversionType = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
                if (conversionType == null)
                {
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        conversionType = assembly.GetType("UnityEngine.ImageConversion");
                        if (conversionType != null) break;
                    }
                }

                if (conversionType == null) return null;
                var method = conversionType.GetMethod("EncodeToPNG", new[] { typeof(Texture2D) });
                return method != null ? method.Invoke(null, new object[] { texture }) as byte[] : null;
            }
            catch (Exception error)
            {
                Debug.Log("Screenshot encode failed: " + error.Message);
                return null;
            }
        }

        private static void CaptureScreenshotViaReflection(string shotPath, int scale = 1)
        {
            try
            {
                var captureType = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
                if (captureType == null)
                {
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        captureType = assembly.GetType("UnityEngine.ScreenCapture");
                        if (captureType != null) break;
                    }
                }

                if (captureType == null) return;
                var method = captureType.GetMethod("CaptureScreenshot", new[] { typeof(string), typeof(int) });
                if (method != null) method.Invoke(null, new object[] { shotPath, scale });
            }
            catch (Exception error)
            {
                Debug.Log("Screenshot capture failed: " + error.Message);
            }
        }

        private IEnumerator ScreenshotRoutine(string shotPath, string sheet, bool push, float delay, bool buildSelect, string buildLevel, bool buildAuto, bool buildTopple, bool buildCodex, int worldOverride)
        {
            // -shotBuilt, -shotStep <n>: screenshots show every landmark finished or at a step (display only, the save is untouched).
            var arguments = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(arguments, "-shotStep");
            if (Array.IndexOf(arguments, "-shotBuilt") >= 0) shotStep = 99;
            else if (at >= 0 && at + 1 < arguments.Length) int.TryParse(arguments[at + 1], out shotStep);
            if (shotStep >= 0) RefreshWorld();
            yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, delay));
            if (worldOverride >= 0 && Session != null)
            {
                Session.Kingdom.SetWorldIndex(worldOverride);
                RefreshWorld();
                yield return new WaitForSecondsRealtime(0.5f);
            }

            if ((buildSelect || buildCodex) && BuildMode != null)
            {
                BuildMode.Open();
                yield return new WaitForSecondsRealtime(0.6f);
                if (buildCodex)
                {
                    BuildMode.OpenCodex();
                    yield return new WaitForSecondsRealtime(0.5f);
                }
            }
            else if (!string.IsNullOrEmpty(buildLevel) && BuildMode != null)
            {
                BuildMode.OpenLevel(buildLevel);
                yield return new WaitForSecondsRealtime(0.6f);
                if (buildAuto)
                {
                    BuildMode.AutoPlace();
                    yield return new WaitForSecondsRealtime(0.4f);
                }

                if (buildTopple)
                {
                    BuildMode.Topple();
                    var timeout = 20f;
                    while (BuildMode.Busy && timeout > 0f)
                    {
                        timeout -= Time.unscaledDeltaTime;
                        yield return null;
                    }

                    yield return new WaitForSecondsRealtime(0.6f);
                }
            }

            if (push)
            {
                RequestPush();
                yield return new WaitForSecondsRealtime(shotPushWait);
            }
            else
            {
                yield return LogRenderCost("world " + worldOverride);
            }

            if (!string.IsNullOrEmpty(sheet) && Hud != null && Hud.Controller != null)
            {
                Hud.Controller.OpenSheetByName(sheet);
                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (shotWidth > 0 && shotHeight > 0)
            {
                yield return CaptureToTexture(shotPath, shotWidth, shotHeight);
            }
            else
            {
                var directory = Path.GetDirectoryName(shotPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
                CaptureScreenshotViaReflection(shotPath, shotScale);
                yield return new WaitForSecondsRealtime(0.6f);
                Debug.Log("GameLauncher: screenshot written " + shotPath);
            }

            Application.Quit(0);
        }

        private void SetupErrorCamera()
        {
            MainCamera = Camera.main;
            if (MainCamera == null)
            {
                var cameraGo = new GameObject("ErrorCamera");
                MainCamera = cameraGo.AddComponent<Camera>();
                cameraGo.AddComponent<AudioListener>();
            }

            MainCamera.clearFlags = CameraClearFlags.SolidColor;
            MainCamera.backgroundColor = new Color(0.1f, 0.1f, 0.12f);
        }

        public void SetPersistenceEnabled(bool enabled)
        {
            SaveStore = enabled ? new LocalSaveStore(SaveDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "DominoRush")) : null;
        }

        private void CreateSession()
        {
            SetPersistenceEnabled(true);
            PrototypeSession loadedSession = null;
            if (SaveStore != null)
            {
                var loaded = SaveStore.Load();
                SaveWarning = loaded.warning;
                if (!loaded.fresh && loaded.data != null)
                {
                    loadedSession = PrototypeSession.FromSave(Config, loaded.data);
                }
            }

            Session = loadedSession ?? new PrototypeSession(Config, SeededRng.NewSeed());
            Ftue.Reset();
            Busy = false;
            PromptKind = null;
            PromptResult = null;
            LastOutcomeText = string.Empty;
            ShowInviteTeaser = false;
            ShowFtueOverlay = false;
            ShowWorldMap = false;
            if (Session.TotalPushes > 0 && Session.FtueConsumed())
            {
                ShowInviteTeaser = Session.FtueProgress() >= 5 && !Session.FtueFinished;
            }

            Session.ApplyRegen();
            GrantDailyGift();

            FtueStageKey = null;
            UpdateFtueStage();
            RefreshWorld(); // a returning player finds the kingdom as it was
        }

        private void GrantDailyGift()
        {
            if (!Session.TryDailyGift()) return;
            SetBanner("Daily gift: +" + Config.dailies.giftPushes + (Config.dailies.giftPushes == 1 ? " push" : " pushes"));
        }

        private void SetupScene()
        {
            var existingCamera = Camera.main;
            if (existingCamera != null)
            {
                MainCamera = existingCamera;
            }
            else
            {
                var cameraGo = new GameObject("MainCamera");
                cameraGo.tag = "MainCamera";
                MainCamera = cameraGo.AddComponent<Camera>();
            }

            if (MainCamera.GetComponent<AudioListener>() == null) MainCamera.gameObject.AddComponent<AudioListener>();
            MainCamera.clearFlags = CameraClearFlags.SolidColor;
            MainCamera.backgroundColor = new Color(0.55f, 0.78f, 0.94f);
            MainCamera.fieldOfView = 53f;
            MainCamera.nearClipPlane = 0.1f;
            MainCamera.farClipPlane = 120f;
            MainCamera.allowHDR = true;
            MainCamera.allowMSAA = true;

            var light = FindFirstObjectByType<Light>();
            if (light == null)
            {
                var lightGo = new GameObject("KeyLight");
                light = lightGo.AddComponent<Light>();
            }

            light.type = LightType.Directional;
            light.color = new Color(1f, 0.95f, 0.78f);
            light.intensity = RealisticLook ? 1.05f : 0.9f; // lit albedo stays under 1.0, so cast shadows and hue survive the tonemapper
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            light.shadowBias = 0.05f;
            light.shadowNormalBias = 0.4f;
            light.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.86f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.86f, 0.9f, 0.72f);
            RenderSettings.ambientGroundColor = new Color(0.6f, 0.56f, 0.42f);
            RenderSettings.fog = false;
            var skyShader = Shader.Find("DominoRush/SkyGradient");
            if (skyShader != null)
            {
                var sky = new Material(skyShader);
                if (sky.HasProperty("_TopColor")) sky.SetColor("_TopColor", RealisticLook ? new Color(0.20f, 0.42f, 0.80f) : new Color(0.05f, 0.45f, 0.98f));
                if (sky.HasProperty("_HorizonColor")) sky.SetColor("_HorizonColor", RealisticLook ? new Color(0.80f, 0.88f, 0.95f) : new Color(0.66f, 0.93f, 1f));
                if (sky.HasProperty("_BottomColor")) sky.SetColor("_BottomColor", new Color(0.08f, 0.55f, 0.95f));
                if (sky.HasProperty("_SunColor")) sky.SetColor("_SunColor", new Color(1f, 0.9f, 0.6f));
                if (sky.HasProperty("_SunIntensity")) sky.SetFloat("_SunIntensity", 6.5f);
                RenderSettings.skybox = sky;
                MainCamera.clearFlags = CameraClearFlags.Skybox;
            }

            // Realistic look: a photographed sky, which also feeds the reflections on marble and wood.
            var photoSky = RealisticLook ? Resources.Load<Material>("RealMaterials/Sky") : null;
            if (photoSky != null)
            {
                RenderSettings.skybox = photoSky;
                MainCamera.clearFlags = CameraClearFlags.Skybox;
                var skyCube = photoSky.GetTexture("_Tex");
                if (skyCube != null)
                {
                    RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = skyCube;
                }
            }

            World = GreyboxWorldBuilder.Build(Config);
            CaptureAmbientHomes();

            Rig = gameObject.AddComponent<CameraRig>();
            var homePosition = new Vector3(0f, 10.5f, -14.5f);
            var homeRotation = Quaternion.LookRotation(new Vector3(0f, 0.2f, 4.1f) - homePosition);
            var focusPosition = new Vector3(0f, 7.2f, -6.9f);
            var focusRotation = Quaternion.LookRotation(new Vector3(0f, 1.0f, 4.5f) - focusPosition);
            Rig.Configure(MainCamera, homePosition, homeRotation, focusPosition, focusRotation);
            Rig.SetCourse(World.dominoes);

            AudioDirector = gameObject.AddComponent<AudioDirector>();
            AudioDirector.Initialize(transform);
            Director = gameObject.AddComponent<TumblePresentationDirector>();
            Director.Configure(World, AudioDirector, Rig, this);
            SetupPostProcessing();
        }

        private Material worldSky;

        // Sky, sunlight and bounce light of each world.
        private void ApplyAtmosphere(int world)
        {
            var top = new[] { new Color(0.13f, 0.44f, 0.94f), new Color(0.36f, 0.62f, 0.98f), new Color(0.06f, 0.04f, 0.18f), new Color(0.24f, 0.56f, 1f), new Color(0.3f, 0.66f, 0.86f), new Color(0.02f, 0.03f, 0.14f) };
            var horizon = new[] { new Color(0.55f, 0.84f, 1f), new Color(1f, 0.78f, 0.88f), new Color(0.36f, 0.22f, 0.6f), new Color(0.6f, 0.84f, 1f), new Color(0.7f, 0.9f, 1f), new Color(0.3f, 0.2f, 0.5f) };
            var light = new[] { new Color(1f, 0.95f, 0.78f), new Color(1f, 0.92f, 0.86f), new Color(0.74f, 0.72f, 1f), new Color(1f, 0.97f, 0.9f), new Color(1f, 0.9f, 0.72f), new Color(0.66f, 0.74f, 1f) };
            var strength = new[] { 1.05f, 1.0f, 1.3f, 1.1f, 1.05f, 1.35f };
            var sky = new[] { new Color(0.68f, 0.86f, 1f), new Color(0.86f, 0.84f, 1f), new Color(0.72f, 0.66f, 1f), new Color(0.74f, 0.88f, 1f), new Color(0.78f, 0.84f, 0.94f), new Color(0.62f, 0.66f, 1f) };
            var bounce = new[] { new Color(0.6f, 0.56f, 0.42f), new Color(0.72f, 0.5f, 0.56f), new Color(0.46f, 0.38f, 0.66f), new Color(0.66f, 0.7f, 0.66f), new Color(0.62f, 0.52f, 0.4f), new Color(0.42f, 0.38f, 0.62f) };
            var night = world == 2 || world == 5;

            if (worldSky == null)
            {
                var shader = Shader.Find("DominoRush/SkyGradient");
                if (shader != null) worldSky = new Material(shader);
            }

            if (worldSky != null)
            {
                worldSky.SetColor("_TopColor", top[world]);
                worldSky.SetColor("_HorizonColor", horizon[world]);
                worldSky.SetColor("_BottomColor", horizon[world]);
                worldSky.SetColor("_SunColor", night ? new Color(0.94f, 0.94f, 1f) : new Color(1f, 0.92f, 0.72f));
                worldSky.SetVector("_SunDirection", night ? new Vector4(0.16f, 0.24f, 1f, 0f) : new Vector4(0.35f, 0.5f, 0.6f, 0f));
                worldSky.SetFloat("_SunSize", world == 5 ? 0.13f : world == 2 ? 0.005f : 0.045f); // the festival has its big moon, the cavern no sun
                worldSky.SetFloat("_SunIntensity", world == 5 ? 1.1f : world == 2 ? 0f : 4f);
                worldSky.SetFloat("_SunGlow", world == 2 ? 0f : 0.5f);
                worldSky.SetFloat("_CloudCoverage", night ? 0f : world == 3 ? 0.62f : 0.46f);
                worldSky.SetColor("_CloudColor", night ? top[world] : Color.white);
            }

            if (worldSky != null) RenderSettings.skybox = worldSky; // the photographed sky stays for reflections
            RenderSettings.reflectionIntensity = night ? 0.35f : 1f;
            RenderSettings.ambientSkyColor = sky[world];
            RenderSettings.ambientEquatorColor = world == 0 ? new Color(0.86f, 0.9f, 0.72f) : Color.Lerp(sky[world], horizon[world], 0.5f);
            RenderSettings.ambientGroundColor = bounce[world];
            var key = FindFirstObjectByType<Light>();
            if (key == null) return;
            key.color = light[world];
            key.intensity = strength[world];
        }

        public void PlayHudCoinStream(Vector3 worldPosition, int amount)
        {
            if (Hud == null || Hud.Controller == null || MainCamera == null) return;
            var screen = MainCamera.WorldToScreenPoint(worldPosition);
            if (screen.z < 0f) screen = new Vector3(Screen.width * 0.5f, Screen.height * 0.52f, 1f);
            screen.x = Mathf.Clamp(screen.x, 48f, Screen.width - 48f);
            screen.y = Mathf.Clamp(screen.y, Screen.height * 0.24f, Screen.height - 140f);
            Hud.Controller.PlayHudCoinStream(screen, amount);
        }

        public void PlayHudCelebration(bool grand)
        {
            if (Hud != null && Hud.Controller != null) Hud.Controller.PlayHudCelebration(grand);
        }

        private void SetupPostProcessing()
        {
            if (MainCamera == null) return;
            var desktop = Application.platform == RuntimePlatform.WindowsPlayer
                || Application.platform == RuntimePlatform.WindowsEditor
                || Application.platform == RuntimePlatform.OSXPlayer
                || Application.platform == RuntimePlatform.OSXEditor
                || Application.platform == RuntimePlatform.LinuxPlayer
                || Application.platform == RuntimePlatform.LinuxEditor;
            var camData = MainCamera.GetUniversalAdditionalCameraData();
            if (camData == null) return;
            camData.renderPostProcessing = true;
            MainCamera.allowHDR = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = desktop ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            // Phones: 4x MSAA plus SMAA is two anti-aliasing passes on a small, dense screen. One cheap FXAA pass is enough.
            var lowEndPhone = !desktop && SystemInfo.systemMemorySize < 4096;
            if (!desktop)
            {
                MainCamera.allowMSAA = false;
                camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                // A 1440-wide screen has 1.8 times the pixels of a 1080 one: only strong phones draw them all. Menus are always full size.
                var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (pipeline != null) pipeline.renderScale = Mathf.Min(1f, (SystemInfo.systemMemorySize >= 7000 ? 1440f : 1080f) / Mathf.Min(Screen.width, Screen.height));
            }

            // Realistic look: smooth shading, no ink outline. Set RealisticLook to false for the toon look.
            Shader.SetGlobalFloat("_DominoRealistic", RealisticLook ? 1f : 0f);
            Shader.SetGlobalFloat("_DominoOutline", RealisticLook || lowEndPhone ? 0f : 1f);

            if (lowEndPhone)
            {
                var keyLight = FindFirstObjectByType<Light>();
                if (keyLight != null) keyLight.shadows = LightShadows.Hard;
            }

            var volumeGo = new GameObject("PostFxVolume");
            volumeGo.transform.SetParent(transform, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 20f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "TumblePostFx";

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral); // ACES turned white to grey and the candy colours to mud

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(RealisticLook ? 0.35f : 0.7f);
            bloom.scatter.Override(0.62f);
            bloom.tint.Override(new Color(1f, 0.95f, 0.84f));
            bloom.active = !lowEndPhone; // bloom is the most expensive effect here; phones under 4 GB skip it

            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.32f); // whites stay white after the tonemapper
            color.contrast.Override(8f);
            color.saturation.Override(6f);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(new Color(0.06f, 0.03f, 0.16f));

            volume.sharedProfile = profile;
        }

        public void SelectLane(string lane)
        {
            if (Busy || Session == null) return;
            if (Array.IndexOf(LaneIds.All, lane) < 0) return;
            if (SelectedLane != lane && AudioDirector != null) AudioDirector.PlayUiClick();
            SelectedLane = lane;
        }

        public void RequestPush()
        {
            if (Busy || Session == null) return;
            if (AudioDirector != null) { AudioDirector.PlayUiClick(); AudioDirector.Haptic(HapticStrength.Light); }
            Session.ApplyRegen();
            if (Session.Pushes <= 0)
            {
                SetBanner("No pushes left. Next push in " + ProfileService.FormatTimer(Session.SecondsToNextPush()));
                AudioDirector.PlayError();
                return;
            }

            var hadPending = Session.HasPendingToken;
            var result = Session.Push(SelectedLane);
            if (!result.ok)
            {
                SetBanner("That push did not go through. Try again.");
                AudioDirector.PlayError();
                return;
            }

            SaveNow(); // the outcome is committed: killing the app mid-animation must not re-roll it

            CloseModals();
            PromptKind = null;
            PromptResult = null;
            if (hadPending && Session.LastRaidResolution != null && Session.LastRaidResolution.targetId != null)
            {
                // The pending token was auto-resolved on the recommended target before this Push.
            }

            LastOutcomeText = result.outcome;
            Ftue.Mark("first_push", Time.time);
            if (result.outcome == TumbleOutcomes.Raid) Ftue.Mark("first_raid", Time.time);
            if (result.outcome == TumbleOutcomes.Relic) Ftue.Mark("first_relic", Time.time);
            Busy = true;
            BusyCompleted = false;
            Director.Play(result, OnPushSettled);
            UpdateFtueStage();
        }

        public void RequestSkip()
        {
            if (!Busy || Director == null) return;
            if (AudioDirector != null) AudioDirector.PlayUiClick();
            Director.Skip();
        }

        private void OnPushSettled(TumbleResult result)
        {
            Busy = false;
            BusyCompleted = true;
            GrantDailyGift(); // a gift that found the pushes full at launch fits after the first push
            RefreshWorld();
            SaveNow();
            UpdateFtueStage();
            if (Session.FtueProgress() >= 5 && !ShowInviteTeaser && !Session.FtueFinished)
            {
                ShowInviteTeaser = true;
            }
        }

        public void RequestUpgradeLandmark(int index)
        {
            if (Busy || Session == null) return;
            var landmarkName = index >= 0 && index < Session.Kingdom.Landmarks.Count ? Session.Kingdom.Landmarks[index].name : "Landmark";
            var result = Session.TryUpgradeLandmark(index);
            if (!result.ok)
            {
                SetBanner(result.error == "NotEnoughCurrency" ? "You need more coins for " + landmarkName + "."
                    : result.error == "NotEnoughShields" ? landmarkName + " needs shields. Push Guard."
                    : result.error == "NotEnoughDust" ? landmarkName + " needs relic dust. Push Relics."
                    : landmarkName + " cannot be built right now.");
                AudioDirector.PlayError();
                return;
            }

            Ftue.Mark("first_upgrade", Time.time);
            if (Rig != null && World != null && result.landmarkIndex >= 0 && result.landmarkIndex < World.landmarks.Count)
            {
                Rig.LookAtLandmark(World.landmarks[result.landmarkIndex].root.transform.position);
                Rig.SetShot(CameraShot.Upgrade);
            }

            CheerRocco(result.worldCompleted ? 3.4f : result.landmarkCompleted ? 2.2f : 1.2f);
            var upgradeVfx = Director != null ? Director.GetComponent<VfxDirector>() : null;
            if (upgradeVfx != null && World != null && result.landmarkIndex >= 0 && result.landmarkIndex < World.landmarks.Count)
            {
                var anchor = World.landmarks[result.landmarkIndex].anchor;
                upgradeVfx.UpgradeBurst(anchor != null ? anchor.position : World.root.position + Vector3.up * 1.5f, result.worldCompleted || result.landmarkCompleted);
            }

            if (result.worldCompleted && upgradeVfx != null && World != null && World.root != null)
            {
                upgradeVfx.Fireworks(World.root.position + new Vector3(0f, 4.2f, 2f));
            }
            if (result.repaired)
            {
                AudioDirector.PlayBuildTap();
                AudioDirector.PlayUpgrade();
                AudioDirector.Haptic(HapticStrength.Light);
                SetBanner("Repaired " + landmarkName + "! " + Config.incoming.rebuildRewardCoins + " coins back");
            }
            else if (result.worldCompleted)
            {
                AudioDirector.PlayWorldComplete();
                AudioDirector.Haptic(HapticStrength.Heavy);
                if (Rig != null) Rig.SetShot(CameraShot.WorldComplete);
                ShowWorldBeacon();
                RefreshWorld(); // the finished kingdom stays in view; ReturnHome opens the next one
                Busy = true;
                var completedWorldName = Session.Kingdom.WorldName;
                var tour = Session.Kingdom.Tour;
                Session.AdvanceWorldIfComplete();
                if (Session.Kingdom.Tour > tour) SetBanner(DominoRush.Core.UI.UiContent.TourLine(Session, Config));
                else
                {
                    SetBanner(completedWorldName + " complete! +" + Config.worldRewards.worldGems + " gems. " + Session.Kingdom.WorldName + " unlocked!");
                }
            }
            else if (result.landmarkCompleted)
            {
                AudioDirector.PlayJackpot();
                AudioDirector.Haptic(HapticStrength.Medium);
                SetBanner(landmarkName + " is finished! +" + Config.worldRewards.landmarkGems + " gems");
            }
            else
            {
                AudioDirector.PlayBuildTap();
                AudioDirector.PlayUpgrade();
                AudioDirector.Haptic(HapticStrength.Light);
                SetBanner(landmarkName + " upgraded: " + result.newStep + " of " + Config.design.upgradeStepsPerLandmark);
            }

            if (!result.worldCompleted) RefreshWorld();
            StartCoroutine(PopLandmark(result.landmarkIndex));
            if (returnHome != null) StopCoroutine(returnHome);
            returnHome = StartCoroutine(result.worldCompleted ? OpenNextWorld() : ReturnHome(1.8f));
            SaveNow();
            UpdateFtueStage();
        }

        private float lastActive;
        private Coroutine returnHome;

        private IEnumerator OpenNextWorld()
        {
            yield return new WaitForSeconds(3.5f);
            Busy = false;
            RefreshWorld();
            if (Rig != null) Rig.SetShot(CameraShot.Home);
        }

        private IEnumerator ReturnHome(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (Director != null) Director.EndStrike();
            if (!Busy && Rig != null && (BuildMode == null || !BuildMode.Active)) Rig.SetShot(CameraShot.Home);
        }

        // What the player bought is worn in every world.
        public void ApplyCosmetics()
        {
            if (World == null || Session == null) return;
            GreyboxWorldBuilder.SetRoccoOutfit(World, Session.Shop.IsOwned("rocco-skin") ? "astro" : GreyboxWorldBuilder.OutfitForWorld(World.themeWorldIndex));
            GreyboxWorldBuilder.SetGoldenDominoes(World, Session.Shop.IsOwned("golden-dominoes"));
        }

        // Attacks found on return are shown once: the board and the save follow first.
        public void ShowAttackDamage()
        {
            RefreshWorld();
            SaveNow();
        }

        public void RequestIncomingWreck()
        {
            if (Busy || Session == null) return;
            var result = Session.SimulateIncomingWreck();
            RefreshWorld();
            if (!result.ok) SetBanner("Nothing is built yet, so there is nothing to attack.");
            else if (result.blocked)
            {
                AudioDirector.PlayShield();
                AudioDirector.Haptic(HapticStrength.Light);
                SetBanner("Your shield blocked an attack! +" + result.coins + " coins");
            }
            else if (result.ok && result.landmarkIndex >= 0)
            {
                AudioDirector.PlayWreck();
                AudioDirector.PlayShieldBreak();
                AudioDirector.Haptic(HapticStrength.Medium);
                SetBanner("A rival damaged " + Session.Kingdom.Landmarks[result.landmarkIndex].name + ". Tap it to repair.");
            }

            SaveNow();
        }

        public void ResolvePendingTarget(string targetId, int stokeBonusBp = -1)
        {
            if (Busy || Session == null || !Session.HasPendingToken) return;
            if (Session.PendingTokenKind == "raid")
            {
                var combo = Session.RaidComboPercent;
                var launch = Session.ResolveRaid(targetId, stokeBonusBp);
                if (!launch.ok)
                {
                    SetBanner("The raid did not go through. Try again.");
                    AudioDirector.PlayError();
                    return;
                }

                AudioDirector.PlayRaid();
                AudioDirector.PlayCoin();
                AudioDirector.Haptic(HapticStrength.Medium);
                var rival = Session.Raids.Rivals.Find(r => r.id == launch.targetId);
                var grade = DominoRush.Features.Raid.StokeMath.Grade(Math.Max(0, stokeBonusBp), rival != null ? rival.profile.strikeBonusBp : 10000);
                Director.StrikeRival(launch.targetId, stokeBonusBp > 0 ? grade : stokeBonusBp == 0 ? "OFF THE MARK" : "RAID WON", launch.stolen, false);
                SetBanner((stokeBonusBp >= 0 ? (stokeBonusBp == 0 ? "Off the mark! " : grade + "! ") : "Raid won! ") + "+" + launch.stolen + " coins" + (combo > 0 ? " with your combo" : string.Empty)
                    + (launch.revenge ? ", with revenge bonus" : launch.shieldBroken ? ". Their shield took half" : string.Empty));
            }
            else if (Session.PendingTokenKind == "wreck")
            {
                var wreck = Session.ResolveWreck(targetId);
                if (!wreck.ok)
                {
                    SetBanner("The wreck did not go through. Try again.");
                    AudioDirector.PlayError();
                    return;
                }

                AudioDirector.PlayWreck();
                AudioDirector.Haptic(HapticStrength.Medium);
                Director.StrikeRival(wreck.targetId, wreck.shieldBroken ? "SHIELD BROKEN" : "DIRECT HIT", wreck.coins, true);
                SetBanner((wreck.shieldBroken ? "Their shield is broken! +" : "Their landmark is down! +") + wreck.coins + " coins");
            }

            PromptKind = null;
            PromptResult = null;
            if (returnHome != null) StopCoroutine(returnHome);
            returnHome = StartCoroutine(ReturnHome(1.5f));
            RefreshWorld();
            SaveNow();
            UpdateFtueStage();
        }

        public void ConfirmPrompt()
        {
            if (PromptKind == null && !Session.HasPendingToken) return;
            ResolvePendingTarget(null);
        }

        public void DismissPrompt()
        {
            PromptKind = null;
            PromptResult = null;
        }

        public void DismissFtueOverlay()
        {
            ShowFtueOverlay = false;
            FtueStageKey = null;
            var gift = Session != null ? Session.MarkFtueFinished() : 0;
            if (gift > 0) SetBanner("Rocco's gift: +" + gift + " pushes!");
            SaveNow();
        }

        public void AcknowledgeFtueStage()
        {
            ShowFtueOverlay = false;
            ftueAcknowledgedStage = FtueStageKey;
        }

        public void RequestReset()
        {
            if (Config == null) return;
            if (BuildMode != null && BuildMode.Active) BuildMode.Close();
            if (Director != null)
            {
                Director.EndHitStop(); // StopAllCoroutines would leave the game frozen in slow motion
                Director.StopAllCoroutines();
                Director.ResetDominoes();
                Busy = false;
            }

            if (SaveStore != null && File.Exists(SaveStore.FilePath))
            {
                try { File.Delete(SaveStore.FilePath); File.Delete(SaveStore.BackupPath); } catch { }
            }

            if (SaveStore == null) SetPersistenceEnabled(true);
            Session = new PrototypeSession(Config, SeededRng.NewSeed());
            Session.ApplyRegen();
            Ftue.Reset();
            if (returnHome != null) StopCoroutine(returnHome);
            ShowInviteTeaser = ShowFtueOverlay = false; // the lessons start over
            PromptKind = null;
            PromptResult = null;
            ShowRaid = ShowAlbum = ShowEvents = ShowSettings = false;
            Banner = string.Empty;
            RefreshWorld();
            if (Hud != null) Hud.NotifyReset();
            SetBanner("Fresh start! Rocco is waiting for your first push.");
            SaveNow();
        }

        public void RequestDailyCycle()
        {
            if (Busy || Session == null) return;
            Session.ApplyDailyGrants();
            RefreshWorld();
            SaveNow();
            SetBanner("One day passed: rival vaults grew and pushes are full.");
        }

        // Phones kill backgrounded apps without warning, so progress is written when the app leaves the screen.
        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveNow();
            else if (Session != null && AudioDirector != null && !Busy) GrantDailyGift(); // back after midnight without a restart
        }

        private void OnApplicationQuit()
        {
            SaveNow();
        }

        public void SaveNow()
        {
            if (SaveStore == null || Session == null) return;
            try
            {
                SaveStore.Save(Session.CaptureState());
            }
            catch (Exception error)
            {
                SaveWarning = error.Message;
                SetBanner("Could not save progress: " + error.Message);
            }
        }

        public void CloseModals()
        {
            ShowRaid = false;
            ShowAlbum = false;
            ShowEvents = false;
            ShowSettings = false;
            ShowWorldMap = false;
            if (Hud != null) Hud.CloseSheet();
        }

        public void CloseAllPanels()
        {
            CloseModals();
            ShowDev = false;
        }

        public string DebugSnapshot()
        {
            if (Session == null || Config == null) return "no session";
            var inactive = 0;
            foreach (var slot in Session.Events.Slots(Session.Clock())) if (!slot.active) inactive++;
            return "config " + Config.configVersion + " | seed " + Session.SeedValue + " | rev " + Session.Revision + " | total pushes " + Session.TotalPushes +
                   "\nwallet " + Session.Coins + "c | faucets T" + Session.FaucetTumble + " R" + Session.FaucetRaid + " Q" + Session.FaucetQuestsEvents + " G" + Session.FaucetGiftsAds +
                   " | sinks " + Session.SinkCoins + " | delta " + Session.Reconcile() +
                   "\npush " + Session.Pushes + "/" + Config.pushes.capacity + " next " + ProfileService.FormatTimer(Session.SecondsToNextPush()) +
                   " | charge " + Session.Charge + "/" + Session.ChargeMax + " | charged pushes " + Session.ChargedPushes + " big " + Session.ChargedBigMoments +
                   " | shields " + Session.Shields + "/" + Config.shields.cap +
                   "\nlevel " + Session.Level + " xp " + Session.XP + " | cards " + Session.Album.UniqueCards + "/" + Session.Album.LiveCards + " dust " + Session.Album.Dust +
                   " | pass tier " + Session.Pass.Tier + " xp " + Session.Pass.Xp +
                   "\nworld " + Session.Kingdom.WorldName + " (" + (Session.Kingdom.WorldIndex + 1) + "/" + Config.worlds.Length + ") | landmarks " + Session.Kingdom.CompletedLandmarks +
                   " | raids " + Session.RaidsLaunched + " | wrecks " + (Session.WreckShieldBreaks + Session.WreckDamages) +
                   " | events inactive " + inactive +
                   "\nftue " + Ftue.Summary() + " | last " + (LastOutcomeText.Length > 0 ? LastOutcomeText : "-") + " | replay " + (Session.LastResult != null ? Session.LastResult.replayHash : "-");
        }

        public void SetBanner(string text)
        {
            Banner = text ?? string.Empty;
            BannerTime = Time.time;
        }

        public void ShowPrompt(string kind, TumbleResult result)
        {
            PromptKind = kind;
            PromptResult = result;
            if (Session != null && Session.HasPendingToken) ShowFtueOverlay = false;
        }

        public LandmarkProgress LandmarkAt(int index)
        {
            if (Session == null || index < 0 || index >= Session.Kingdom.Landmarks.Count) return null;
            return Session.Kingdom.Landmarks[index];
        }

        public void UpdateFtueStage()
        {
            if (Session == null || Config.ftue == null || Config.ftue.stages == null) return;
            var progress = Session.FtueProgress();
            if (Session.FtueFinished || progress >= 5)
            {
                ShowFtueOverlay = false;
                return;
            }

            // A tip explains what the player has just seen, never what may come later. The raid explains itself in its own
            // window, and the shield in the closing dialog, so two tips are left: the first coins and the first relic.
            if (progress != 1 && progress != 4)
            {
                ShowFtueOverlay = false;
                return;
            }

            var stageIndex = Mathf.Min(progress == 1 ? 1 : 3, Config.ftue.stages.Length - 1);
            var stage = Config.ftue.stages[stageIndex];
            if (stage == null) return;
            if (FtueStageKey != stage.key)
            {
                FtueStageKey = stage.key;
                FtueStageTitle = stage.title;
                FtueStageBubble = stage.bubble;
                if (stage.key != ftueAcknowledgedStage) ShowFtueOverlay = true;
            }
        }

        // An older save that rested on the finished last world moves on when it loads.
        public void ShowNewTour()
        {
            SetBanner(DominoRush.Core.UI.UiContent.TourLine(Session, Config));
            RefreshWorld();
        }

        private void RefreshWorld()
        {
            if (World == null || Session == null) return;
            if (worldSky == null) ApplyAtmosphere(World.themeWorldIndex);
            if (World.themeWorldIndex != Session.Kingdom.WorldIndex)
            {
                GreyboxWorldBuilder.ApplyWorldTheme(World, Config, Session.Kingdom.WorldIndex);
                ApplyAtmosphere(World.themeWorldIndex);
            }

            for (var i = 0; i < World.landmarks.Count && i < Session.Kingdom.Landmarks.Count; i++)
            {
                var landmark = Session.Kingdom.Landmarks[i];
                GreyboxWorldBuilder.ApplyLandmarkState(World.landmarks[i], shotStep >= 0 ? shotStep : landmark.step, landmark.damaged);
            }

            if (World.playerShieldRing != null) World.playerShieldRing.SetActive(Session.Shields > 0);
            ApplyCosmetics();
        }

        private void ShowWorldBeacon()
        {
            if (World != null && World.beacon != null)
            {
                World.beacon.SetActive(true);
                StartCoroutine(HideBeaconAfter(7f));
            }
        }

        private System.Collections.IEnumerator HideBeaconAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            HideBeacon();
        }

        public void HideBeacon()
        {
            if (World != null && World.beacon != null) World.beacon.SetActive(false);
        }

        private IEnumerator PopLandmark(int index)
        {
            if (World == null || index < 0 || index >= World.landmarks.Count) yield break;
            var root = World.landmarks[index].root.transform;
            var baseScale = Vector3.one;
            var elapsed = 0f;
            var duration = 0.28f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var k = Mathf.Clamp01(elapsed / duration);
                var scale = 1f + (Mathf.Sin(k * Mathf.PI) * 0.12f);
                root.localScale = baseScale * scale;
                yield return null;
            }

            root.localScale = baseScale;
        }

        private void CaptureAmbientHomes()
        {
            cloudHomes.Clear();
            butterflyHomes.Clear();
            floaterHomes.Clear();
            smokeHomes.Clear();
            if (World == null) return;
            foreach (var cloud in World.clouds) cloudHomes.Add(cloud.localPosition);
            foreach (var butterfly in World.butterflies) butterflyHomes.Add(butterfly.localPosition);
            foreach (var floater in World.floaters) floaterHomes.Add(floater.localPosition);
            foreach (var smoke in World.smokePuffs) smokeHomes.Add(smoke.localPosition);
        }

        private void AnimateAmbientLife()
        {
            if (World == null) return;
            var t = Time.time;
            var reduced = DominoRush.Core.Accessibility.AccessibilitySettings.ReducedMotion;
            for (var i = 0; i < World.clouds.Count && i < cloudHomes.Count; i++)
            {
                var cloud = World.clouds[i];
                if (cloud == null) continue;
                cloud.localPosition = cloudHomes[i] + new Vector3(Mathf.Sin((t * 0.07f) + i * 1.7f) * 1.6f, 0f, 0f);
            }

            for (var i = 0; i < World.floaters.Count && i < floaterHomes.Count; i++)
            {
                var floater = World.floaters[i];
                if (floater == null) continue;
                var bob = reduced ? 0f : Mathf.Sin(t * 0.9f + i * 1.3f) * 0.38f;
                floater.localPosition = floaterHomes[i] + new Vector3(0f, bob, 0f);
                floater.localRotation = Quaternion.Euler(0f, reduced ? 0f : Mathf.Sin(t * 0.5f + i) * 10f, reduced ? 0f : Mathf.Sin(t * 0.7f + i * 2f) * 5f);
            }

            for (var i = 0; i < World.smokePuffs.Count && i < smokeHomes.Count; i++)
            {
                var puff = World.smokePuffs[i];
                if (puff == null) continue;
                var cycle = reduced ? 0.45f : Mathf.Repeat((t * 0.28f) + i * 0.27f, 1f);
                puff.localPosition = smokeHomes[i] + new Vector3(Mathf.Sin(t * 0.9f + i) * 0.14f * cycle, cycle * 1.15f, 0f);
                var sc = 0.35f + cycle * 1.5f;
                puff.localScale = new Vector3(0.28f * sc, 0.24f * sc, 0.28f * sc);
            }

            if (reduced) return;
            for (var i = 0; i < World.butterflies.Count && i < butterflyHomes.Count; i++)
            {
                var butterfly = World.butterflies[i];
                if (butterfly == null) continue;
                var home = butterflyHomes[i];
                butterfly.localPosition = home + new Vector3(Mathf.Sin(t * 1.4f + i * 1.9f) * 0.95f, Mathf.Sin(t * 2.2f + i * 0.7f) * 0.32f, Mathf.Cos(t * 1.1f + i * 1.3f) * 0.75f);
                // One that drifts right up to the camera would cover the line in the middle of a combo.
                if (MainCamera != null) butterfly.localScale = Vector3.one * Mathf.Clamp01((Vector3.Distance(MainCamera.transform.position, butterfly.position) - 3.5f) / 1.5f);
                butterfly.localRotation = Quaternion.Euler(0f, t * 160f + i * 40f, Mathf.Sin(t * 9f + i) * 18f);
            }
        }

        private void Update()
        {
            if (World == null) return;
            // A player reading a menu or looking around needs fewer frames: half rate saves battery.
            if (Busy || Input.touchCount > 0 || Input.anyKey || (BuildMode != null && BuildMode.Active)) lastActive = Time.unscaledTime;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = Time.unscaledTime - lastActive > 10f ? 2 : 1;
            var dt = Time.deltaTime;
            var spin = dt * 40f;
            for (var i = 0; i < World.landmarks.Count; i++)
            {
                var view = World.landmarks[i];
                if (view.emblem != null && view.emblem.activeSelf && view.shownStep >= view.blocks.Length)
                {
                    view.emblem.transform.Rotate(0f, spin, 0f, Space.World);
                }

                if (view.spinner != null && view.spinner.gameObject.activeInHierarchy)
                {
                    view.spinner.Rotate(view.spinAxis, dt * view.spinSpeed, Space.Self);
                }
            }

            AnimateAmbientLife();
            if (!DominoRush.Core.Accessibility.AccessibilitySettings.ReducedMotion) AnimateRocco(dt);
        }

        private float roccoCheer;    // 0 rest, 1 both arms up
        private float roccoCheerUntil;
        private float roccoWave;     // 0 rest, 1 one arm greets
        private float roccoYaw;

        public void CheerRocco(float seconds)
        {
            roccoCheerUntil = Mathf.Max(roccoCheerUntil, Time.time + seconds);
        }

        private void AnimateRocco(float dt)
        {
            if (World.roccoHead == null) return;
            var t = Time.time;
            roccoCheer = Mathf.MoveTowards(roccoCheer, t < roccoCheerUntil ? 1f : 0f, dt * 6f);
            var greets = !Busy && roccoCheer <= 0f && t % 9f > 7.2f;
            roccoWave = Mathf.MoveTowards(roccoWave, greets ? 1f : 0f, dt * 4f);

            // He follows the falling stones, and otherwise looks at the player with a glance to the line now and then.
            var yaw = Mathf.Sin(t * 0.7f) * 5f;
            var glance = !Busy && t % 11f > 4f && t % 11f < 5.4f;
            if ((Busy && roccoCheer <= 0f || glance) && World.dominoes.Count > 0)
            {
                var front = 0;
                for (var i = 0; i < World.dominoes.Count; i++) if (Quaternion.Angle(World.dominoes[i].pivot.rotation, World.dominoes[i].restRotation) > 20f) front = i;
                var local = World.roccoHead.parent.InverseTransformPoint(World.dominoes[front].pivot.position);
                yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -62f, 62f);
            }

            roccoYaw = Mathf.Lerp(roccoYaw, yaw, 1f - Mathf.Exp(-dt * 7f));
            World.roccoHead.localRotation = Quaternion.Euler((Mathf.Sin(t * 1.4f) * 3f) - (roccoCheer * 12f), roccoYaw, (Mathf.Sin(t * 0.9f) * 3f) + (roccoWave * 8f));
            if (World.roccoEyes != null)
            {
                var blink = t % 3.7f < 0.13f || t % 7.4f > 7.15f && t % 7.4f < 7.27f;
                World.roccoEyes.localScale = new Vector3(1f, blink ? 0.12f : 1f + (roccoCheer * 0.12f), 1f);
            }

            var breath = Mathf.Sin(t * 2.1f) * 0.018f;
            if (World.roccoBody != null) World.roccoBody.localScale = new Vector3(0.95f * (1f + breath), 1.1f * (1f - (breath * 0.5f)), 0.8f * (1f + breath));
            var wag = 2.2f + (roccoCheer * 7f);
            if (World.roccoTail != null) World.roccoTail.localRotation = Quaternion.Euler(-16f + Mathf.Sin(t * 1.7f) * 4f, 112f + (Mathf.Sin(t * wag) * 13f), 0f);
            if (World.roccoEarLeft != null) World.roccoEarLeft.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 2.6f) * 7f);
            if (World.roccoEarRight != null) World.roccoEarRight.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Sin(t * 2.3f + 0.7f) * 7f);

            var swing = Mathf.Sin(t * 1.8f) * 5f;
            var shake = Mathf.Sin(t * 15f) * 12f;
            var rest = Mathf.Sin(t * 1.6f) * 4f;
            // From hanging beside the body out and up to over the head.
            if (World.roccoArmLeft != null) World.roccoArmLeft.localRotation = Quaternion.Euler(swing, 0f, Mathf.Lerp(-24f + rest, -145f + shake, roccoCheer));
            if (World.roccoArmRight != null) World.roccoArmRight.localRotation = Quaternion.Euler(-swing, 0f, Mathf.Lerp(24f - rest, 145f + shake, Mathf.Max(roccoCheer, roccoWave)));
        }
    }
}

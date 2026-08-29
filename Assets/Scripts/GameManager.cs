using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TrustNothing
{
    /// <summary>
    /// Lives in the persistent base_scene (with the character). On start it generates
    /// a colour pattern, loads the starting room, then advances through rooms as the
    /// player goes through doors: a door whose colour matches the next colour in the
    /// pattern advances it and loads the next room; a wrong colour sends the player to
    /// a random room without advancing. Completing the pattern loads the final room.
    ///
    /// Rooms are loaded additively (one at a time), and the player is moved to each
    /// room's spawn point. Every scene used must be in Build Settings.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Rooms (scene names, must be in Build Settings)")]
        [SerializeField] private string startRoomScene = "started_room_1";
        [SerializeField] private string[] trapRoomScenes;
        [Tooltip("Loaded when the whole pattern is completed. Empty = just log a win.")]
        [SerializeField] private string finalRoomScene = "";

        [Header("Pattern")]
        [SerializeField] private string[] colorPalette = { "Red", "Blue", "Green", "Yellow" };
        [SerializeField] private int patternLength = 8;

        [Header("Lookup names")]
        [SerializeField] private string spawnName = "player_spwan_pos";
        [SerializeField] private string doorPrefix = "Door_";

        [Header("Maze room")]
        [Tooltip("A room whose scene name contains this is treated as the maze (for the speed boost).")]
        [SerializeField] private string mazeKeyword = "maze";
        [SerializeField] private float mazeSpeedMultiplier = 2f;

        [Header("Character lights")]
        [SerializeField] private string flashlightName = "light_band";
        [SerializeField] private string upperLightName = "upper_light";
        [Tooltip("Rooms whose scene name contains one of these use the flashlight (upper light off).")]
        [SerializeField] private string[] flashlightRoomKeywords = { "whisper", "large" };

        [Header("Loading screen")]
        [Tooltip("Minimum time the loading screen stays up, so it doesn't flicker.")]
        [SerializeField] private float minLoadingSeconds = 0.4f;

        [Header("Main menu")]
        [SerializeField] private string gameName = "TRUST NOTHING";
        [Tooltip("Full-screen background image for the menu (optional).")]
        [SerializeField] private Sprite backgroundImage;

        private const string CreditsBody =
            "Sound Effects — Pixabay\n\n" +
            "Dark room ambience Music — Universfield\n" +
            "Light room ambience Music — Sergei Chetvertnykh\n" +
            "Falling blocks Music — freesound_community\n" +
            "Monster hit Music — freesound_community\n" +
            "Monster miss Music — freesound_community\n" +
            "Monster walking Music — Universfield\n" +
            "Player walking Music — freesound_community\n" +
            "Lazor Music — freesound_community\n" +
            "Whisper / monster voice Music — freesound_community\n" +
            "Ball bouncing Music — Spin Opel\n" +
            "Ball explosion Music — Unknown\n\n" +
            "All sound effects sourced from Pixabay (pixabay.com).";

        private const string KbmControls =
            "Move         — WASD / Arrow Keys\n" +
            "Look         — Mouse\n" +
            "Sprint       — Left Shift\n" +
            "Jump         — Space\n" +
            "Crouch       — Ctrl\n" +
            "Toggle Light — F";

        private const string PadControls =
            "Move         — Left Stick\n" +
            "Look         — Right Stick\n" +
            "Sprint       — L3 (Left Stick Press)\n" +
            "Jump         — A / Cross\n" +
            "Crouch       — B / Circle\n" +
            "Toggle Light — Y / Triangle";

        private GameObject _loadingRoot;
        private RectTransform _loadingFillRt;
        private const float LoadingBarWidth = 600f;
        private GameObject _winRoot;
        private GameObject _menuRoot;
        private GameObject _creditsRoot;
        private GameObject _controlsRoot;
        private Text _sensText;
        private Text _invertText;
        private float _sensitivity = 0.12f;
        private bool _invertYSetting;
        private const float SensStep = 0.02f, SensMin = 0.02f, SensMax = 0.4f;
        private bool _menuOpen;

        private readonly List<string> _pattern = new List<string>();
        private readonly List<string> _roomBag = new List<string>();
        private int _progress;
        private string _currentRoom;
        private ThirdPersonController _player;
        private GameObject _flashlight;
        private GameObject _upperLight;
        private bool _busy;

        /// <summary>The generated colour sequence (useful for the maze map reward).</summary>
        public IReadOnlyList<string> Pattern => _pattern;
        /// <summary>The colour the player currently needs next.</summary>
        public string CurrentColor => _progress < _pattern.Count ? _pattern[_progress] : null;
        /// <summary>How many pattern colours have been completed so far.</summary>
        public int Progress => _progress;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            BuildLoadingUI(); // built while base_scene is active, so it persists
            BuildWinUI();
            BuildMainMenuUI();
        }

        private void Start() => OpenMainMenu();

        /// <summary>Loads the start room and shows the main menu; the game waits for Start.</summary>
        public void OpenMainMenu()
        {
            _progress = 0;
            _menuOpen = true;

            EnsureEventSystem();
            if (_menuRoot != null) _menuRoot.SetActive(true);
            if (_winRoot != null) _winRoot.SetActive(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            FreezePlayer(true);
            LoadRoom(startRoomScene); // shows the room behind the menu, stays frozen
        }

        private void BeginGame()
        {
            _menuOpen = false;
            if (_menuRoot != null) _menuRoot.SetActive(false);

            _roomBag.Clear(); // fresh room order each new game
            ApplyPlayerSettings();
            GeneratePattern();
            FreezePlayer(false);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void GeneratePattern()
        {
            _pattern.Clear();
            for (int i = 0; i < patternLength; i++)
                _pattern.Add(colorPalette[UnityEngine.Random.Range(0, colorPalette.Length)]);
            Debug.Log("Pattern: " + string.Join(", ", _pattern));
        }

        /// <summary>Called by a Door when the player walks through it.</summary>
        public void OnDoorEntered(string color)
        {
            if (_busy) return;

            bool correct = _progress < _pattern.Count &&
                           string.Equals(color, _pattern[_progress], StringComparison.OrdinalIgnoreCase);

            if (correct)
            {
                _progress++;
                Debug.Log($"Correct door ({color}). Progress {_progress}/{_pattern.Count}.");
                if (_progress >= _pattern.Count) { OnPatternComplete(); return; }
                LoadRoom(RandomTrapRoom());
            }
            else
            {
                Debug.Log($"Wrong door ({color}). Sent to a random room.");
                LoadRoom(RandomTrapRoom());
            }
        }

        /// <summary>Reloads the current room (e.g. a trap can call this to restart it).</summary>
        public void RestartRoom()
        {
            if (!string.IsNullOrEmpty(_currentRoom)) LoadRoom(_currentRoom);
        }

        private string RandomTrapRoom()
        {
            // Shuffled bag: every room appears once before any repeats. When the bag is
            // empty it refills and reshuffles.
            if (trapRoomScenes == null || trapRoomScenes.Length == 0) return _currentRoom;
            if (trapRoomScenes.Length == 1) return trapRoomScenes[0];

            if (_roomBag.Count == 0)
            {
                _roomBag.AddRange(trapRoomScenes);
                ShuffleRooms(_roomBag);
                // Don't repeat the room we're leaving as the first of the new cycle.
                if (_roomBag[0] == _currentRoom)
                {
                    int j = UnityEngine.Random.Range(1, _roomBag.Count);
                    (_roomBag[0], _roomBag[j]) = (_roomBag[j], _roomBag[0]);
                }
            }

            string room = _roomBag[0];
            _roomBag.RemoveAt(0);
            return room;
        }

        private static void ShuffleRooms(List<string> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private void OnPatternComplete()
        {
            Debug.Log("Pattern complete — Game Cleared!");
            ShowWin();
        }

        // --- Win screen -------------------------------------------------------

        private void ShowWin()
        {
            EnsureEventSystem();
            if (_winRoot != null) _winRoot.SetActive(true);
            FreezePlayer(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void RestartGame()
        {
            if (_winRoot != null) _winRoot.SetActive(false);
            OpenMainMenu(); // back to the start room + main menu
        }

        private void BuildMainMenuUI()
        {
            var canvasGo = new GameObject("MainMenu", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            // Full-screen background image (or a dark backdrop if none is assigned).
            var bg = new GameObject("Background", typeof(Image));
            var bgRt = (RectTransform)bg.transform;
            bgRt.SetParent(canvasGo.transform, false);
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            var bgImage = bg.GetComponent<Image>();
            if (backgroundImage != null) { bgImage.sprite = backgroundImage; bgImage.color = Color.white; }
            else bgImage.color = new Color(0f, 0f, 0f, 0.85f);

            // Game name at the centre.
            CreateText(bgRt, gameName, 110, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0, 250), new Vector2(1400, 220));

            // Start, Controls, Credits — stacked below the name.
            CreateButton(bgRt, "Start", new Vector2(0, 90), new Vector2(320, 90), BeginGame);
            CreateButton(bgRt, "Controls", new Vector2(0, -20), new Vector2(320, 90), ShowControls);
            CreateButton(bgRt, "Credits", new Vector2(0, -130), new Vector2(320, 90), ShowCredits);

            // Bottom-centre credit line.
            CreateText(bgRt, "Build by Rehan", 34, TextAnchor.LowerCenter,
                new Vector2(0.5f, 0f), new Vector2(0, 40), new Vector2(900, 80));

            BuildCreditsPopup(canvasGo.transform);
            BuildControlsPopup(canvasGo.transform);

            _menuRoot = canvasGo;
            _menuRoot.SetActive(false);
        }

        private void BuildCreditsPopup(Transform parent)
        {
            var root = new GameObject("CreditsPopup", typeof(Image));
            var rootRt = (RectTransform)root.transform;
            rootRt.SetParent(parent, false);
            rootRt.anchorMin = Vector2.zero; rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = rootRt.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.8f); // dim behind

            // Centre panel.
            var panel = new GameObject("Panel", typeof(Image));
            var prt = (RectTransform)panel.transform;
            prt.SetParent(rootRt, false);
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(1000, 760);
            panel.GetComponent<Image>().color = new Color(0.08f, 0.08f, 0.1f, 0.98f);

            CreateText(prt, "Rehan — Solo Developer", 48, TextAnchor.UpperCenter,
                new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(940, 70));

            // Scrollable credits area.
            var scrollGo = new GameObject("Scroll", typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.SetParent(prt, false);
            scrollRt.anchorMin = scrollRt.anchorMax = scrollRt.pivot = new Vector2(0.5f, 1f);
            scrollRt.sizeDelta = new Vector2(900, 500);
            scrollRt.anchoredPosition = new Vector2(0, -130);
            scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.viewport = scrollRt;

            var content = new GameObject("Content", typeof(RectTransform), typeof(Text), typeof(ContentSizeFitter));
            var contentRt = (RectTransform)content.transform;
            contentRt.SetParent(scrollRt, false);
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = new Vector2(20, contentRt.offsetMin.y);
            contentRt.offsetMax = new Vector2(-20, contentRt.offsetMax.y);
            contentRt.anchoredPosition = new Vector2(contentRt.anchoredPosition.x, 0);

            var body = content.GetComponent<Text>();
            body.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            body.fontSize = 28;
            body.color = Color.white;
            body.alignment = TextAnchor.UpperCenter;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.text = CreditsBody;

            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = contentRt;

            CreateButton(prt, "Close", new Vector2(0, -320), new Vector2(240, 70), HideCredits);

            _creditsRoot = root;
            _creditsRoot.SetActive(false);
        }

        private void ShowCredits() { if (_creditsRoot != null) _creditsRoot.SetActive(true); }
        private void HideCredits() { if (_creditsRoot != null) _creditsRoot.SetActive(false); }

        private void BuildControlsPopup(Transform parent)
        {
            var root = new GameObject("ControlsPopup", typeof(Image));
            var rootRt = (RectTransform)root.transform;
            rootRt.SetParent(parent, false);
            rootRt.anchorMin = Vector2.zero; rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = rootRt.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.8f);

            var panel = new GameObject("Panel", typeof(Image));
            var prt = (RectTransform)panel.transform;
            prt.SetParent(rootRt, false);
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(1120, 840);
            panel.GetComponent<Image>().color = new Color(0.08f, 0.08f, 0.1f, 0.98f);

            CreateText(prt, "Controls", 48, TextAnchor.UpperCenter,
                new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(1060, 70));

            // Keyboard & Mouse column (left).
            CreateText(prt, "Keyboard & Mouse", 34, TextAnchor.UpperCenter,
                new Vector2(0.5f, 1f), new Vector2(-280, -130), new Vector2(500, 60));
            var kbm = CreateText(prt, KbmControls, 28, TextAnchor.UpperLeft,
                new Vector2(0.5f, 1f), new Vector2(-280, -210), new Vector2(460, 420));
            kbm.lineSpacing = 1.7f;

            // Controller column (right).
            CreateText(prt, "Controller", 34, TextAnchor.UpperCenter,
                new Vector2(0.5f, 1f), new Vector2(280, -130), new Vector2(500, 60));
            var pad = CreateText(prt, PadControls, 28, TextAnchor.UpperLeft,
                new Vector2(0.5f, 1f), new Vector2(280, -210), new Vector2(460, 420));
            pad.lineSpacing = 1.7f;

            // --- Options: sensitivity + invert Y ---
            CreateText(prt, "Mouse Sensitivity", 30, TextAnchor.MiddleRight,
                new Vector2(0.5f, 0.5f), new Vector2(-190, -250), new Vector2(320, 60));
            CreateButton(prt, "-", new Vector2(30, -250), new Vector2(70, 60), () => AdjustSensitivity(-SensStep));
            _sensText = CreateText(prt, SensLabel(), 30, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(150, -250), new Vector2(140, 60));
            CreateButton(prt, "+", new Vector2(270, -250), new Vector2(70, 60), () => AdjustSensitivity(SensStep));

            _invertText = CreateButton(prt, InvertLabel(), new Vector2(0, -330), new Vector2(420, 70), ToggleInvert);

            CreateButton(prt, "Close", new Vector2(0, -400), new Vector2(240, 70), HideControls);

            _controlsRoot = root;
            _controlsRoot.SetActive(false);
        }

        private void AdjustSensitivity(float delta)
        {
            _sensitivity = Mathf.Clamp(_sensitivity + delta, SensMin, SensMax);
            if (_sensText != null) _sensText.text = SensLabel();
            ApplyPlayerSettings();
        }

        private void ToggleInvert()
        {
            _invertYSetting = !_invertYSetting;
            if (_invertText != null) _invertText.text = InvertLabel();
            ApplyPlayerSettings();
        }

        private void ApplyPlayerSettings()
        {
            if (_player == null) _player = FindAnyObjectByType<ThirdPersonController>();
            if (_player == null) return;
            _player.MouseSensitivity = _sensitivity;
            _player.InvertY = _invertYSetting;
        }

        private string SensLabel() => Mathf.RoundToInt(_sensitivity / SensStep).ToString();
        private string InvertLabel() => "Invert Y: " + (_invertYSetting ? "On" : "Off");

        private void ShowControls() { if (_controlsRoot != null) _controlsRoot.SetActive(true); }
        private void HideControls() { if (_controlsRoot != null) _controlsRoot.SetActive(false); }

        private void BuildWinUI()
        {
            var canvasGo = new GameObject("WinScreen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200; // above everything
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var bg = new GameObject("Backdrop", typeof(Image));
            var bgRt = (RectTransform)bg.transform;
            bgRt.SetParent(canvasGo.transform, false);
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.92f);

            // "Game Cleared" centered.
            CreateText(bgRt, "Game Cleared", 90, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(1000, 160));

            // Restart button below it.
            CreateButton(bgRt, "Restart", new Vector2(0, -70), new Vector2(320, 90), RestartGame);

            // "Made By Rehan" near the bottom (~11% up).
            CreateText(bgRt, "Made By Rehan", 34, TextAnchor.LowerCenter,
                new Vector2(0.5f, 0f), new Vector2(0, 120), new Vector2(900, 80));

            _winRoot = canvasGo;
            _winRoot.SetActive(false);
        }

        private Text CreateText(Transform parent, string content, int size, TextAnchor align,
            Vector2 anchor, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject("Text", typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var t = go.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = content;
            t.fontSize = size;
            t.alignment = align;
            t.color = Color.white;
            return t;
        }

        private Text CreateButton(Transform parent, string label, Vector2 pos, Vector2 size,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Button", typeof(Image), typeof(Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = new Color(0.15f, 0.15f, 0.18f, 1f);
            go.GetComponent<Button>().onClick.AddListener(onClick);

            return CreateText(rt, label, 36, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        }

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(go);
        }

        // --- Room loading -----------------------------------------------------

        public void LoadRoom(string sceneName)
        {
            if (!string.IsNullOrEmpty(sceneName)) StartCoroutine(LoadRoomRoutine(sceneName));
        }

        private IEnumerator LoadRoomRoutine(string sceneName)
        {
            _busy = true;
            float startTime = Time.unscaledTime;

            ShowLoading();       // cover the screen so the mid-load "sky" gap is hidden
            FreezePlayer(true);  // stop the character falling while there is no floor

            if (!string.IsNullOrEmpty(_currentRoom))
            {
                var unload = SceneManager.UnloadSceneAsync(_currentRoom);
                while (unload != null && !unload.isDone)
                {
                    SetLoadingProgress(unload.progress * 0.3f);
                    yield return null;
                }
            }

            var load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            while (load != null && !load.isDone)
            {
                SetLoadingProgress(0.3f + load.progress * 0.7f);
                yield return null;
            }
            SetLoadingProgress(1f);

            _currentRoom = sceneName;
            var scene = SceneManager.GetSceneByName(sceneName);
            if (scene.IsValid())
            {
                SceneManager.SetActiveScene(scene); // use the room's lighting / probes
                SetupDoors(scene);
                MovePlayerToSpawn(scene);
                ApplyRoomSpeed(sceneName);
                ApplyRoomLights(sceneName);
                if (AudioManager.Instance != null) AudioManager.Instance.PlayForRoom(sceneName);
            }

            // Keep the loading screen up for a minimum time so it doesn't flicker.
            while (Time.unscaledTime - startTime < minLoadingSeconds) yield return null;

            if (!_menuOpen) FreezePlayer(false); // stay frozen while the menu is up
            HideLoading();
            _busy = false;
        }

        // --- Loading screen ---------------------------------------------------

        private void ShowLoading()
        {
            if (_loadingRoot != null) _loadingRoot.SetActive(true);
            SetLoadingProgress(0f);
        }

        private void HideLoading()
        {
            if (_loadingRoot != null) _loadingRoot.SetActive(false);
        }

        private void SetLoadingProgress(float p)
        {
            if (_loadingFillRt != null)
                _loadingFillRt.sizeDelta = new Vector2(LoadingBarWidth * Mathf.Clamp01(p), 0f);
        }

        private void FreezePlayer(bool freeze)
        {
            if (_player == null) _player = FindAnyObjectByType<ThirdPersonController>();
            if (_player == null) return;

            _player.enabled = !freeze;
            var rb = _player.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = freeze; // stop it falling through empty space
                if (!freeze) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            }
        }

        private void BuildLoadingUI()
        {
            var canvasGo = new GameObject("LoadingScreen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50; // below the pattern HUD (100), above the game
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            // Full-screen opaque backdrop.
            var bg = new GameObject("Backdrop", typeof(Image));
            var bgRt = (RectTransform)bg.transform;
            bgRt.SetParent(canvasGo.transform, false);
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            bg.GetComponent<Image>().color = Color.black;

            // "Loading..." label.
            var label = new GameObject("Label", typeof(Text));
            var lrt = (RectTransform)label.transform;
            lrt.SetParent(bgRt, false);
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = new Vector2(0, 40);
            lrt.sizeDelta = new Vector2(600, 80);
            var text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "Loading...";
            text.fontSize = 44;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;

            // Progress bar background.
            var barBg = new GameObject("BarBg", typeof(Image));
            var barBgRt = (RectTransform)barBg.transform;
            barBgRt.SetParent(bgRt, false);
            barBgRt.anchorMin = barBgRt.anchorMax = barBgRt.pivot = new Vector2(0.5f, 0.5f);
            barBgRt.anchoredPosition = new Vector2(0, -30);
            barBgRt.sizeDelta = new Vector2(LoadingBarWidth, 26);
            barBg.GetComponent<Image>().color = new Color(0.2f, 0.2f, 0.2f);

            // Progress bar fill: left-anchored, height stretched; width set by progress.
            var fill = new GameObject("Fill", typeof(Image));
            _loadingFillRt = (RectTransform)fill.transform;
            _loadingFillRt.SetParent(barBgRt, false);
            _loadingFillRt.anchorMin = new Vector2(0f, 0f);
            _loadingFillRt.anchorMax = new Vector2(0f, 1f);
            _loadingFillRt.pivot = new Vector2(0f, 0.5f);
            _loadingFillRt.anchoredPosition = Vector2.zero;
            _loadingFillRt.sizeDelta = new Vector2(0f, 0f);
            fill.GetComponent<Image>().color = new Color(0.3f, 0.8f, 0.35f);

            _loadingRoot = canvasGo;
            _loadingRoot.SetActive(false);
        }

        private void SetupDoors(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith(doorPrefix)) continue;
                    var door = t.GetComponent<Door>();
                    if (door == null) door = t.gameObject.AddComponent<Door>();
                    door.Setup(ParseColor(t.name));
                }
            }
        }

        private string ParseColor(string doorName)
        {
            string rest = doorName.Substring(doorPrefix.Length);
            int cut = rest.IndexOfAny(new[] { ' ', '(', '_', '.' });
            return cut >= 0 ? rest.Substring(0, cut) : rest;
        }

        private void ApplyRoomSpeed(string sceneName)
        {
            if (_player == null) return;
            bool isMaze = sceneName.IndexOf(mazeKeyword, StringComparison.OrdinalIgnoreCase) >= 0;
            _player.SpeedMultiplier = isMaze ? mazeSpeedMultiplier : 1f;
        }

        // Flashlight on / upper light off in flashlight rooms (whisper, large); reversed elsewhere.
        private void ApplyRoomLights(string sceneName)
        {
            if (_player == null) return;
            if (_flashlight == null) _flashlight = FindChildObject(_player.transform, flashlightName);
            if (_upperLight == null) _upperLight = FindChildObject(_player.transform, upperLightName);

            bool useFlashlight = false;
            if (flashlightRoomKeywords != null)
            {
                foreach (var kw in flashlightRoomKeywords)
                    if (!string.IsNullOrEmpty(kw) &&
                        sceneName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    { useFlashlight = true; break; }
            }

            if (_flashlight != null) _flashlight.SetActive(useFlashlight);
            if (_upperLight != null) _upperLight.SetActive(!useFlashlight);
        }

        private static GameObject FindChildObject(Transform root, string name)
        {
            foreach (Transform child in root)
            {
                if (child.name == name) return child.gameObject;
                var found = FindChildObject(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private void MovePlayerToSpawn(Scene scene)
        {
            if (_player == null) _player = FindAnyObjectByType<ThirdPersonController>();
            if (_player == null) return;

            Transform spawn = FindInScene(scene, spawnName);
            if (spawn == null) return;

            var rb = _player.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = spawn.position;
                rb.rotation = spawn.rotation;
                //rb.linearVelocity = Vector3.zero;
                //rb.angularVelocity = Vector3.zero;
            }
            _player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
        }

        private static Transform FindInScene(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            }
            return null;
        }
    }
}

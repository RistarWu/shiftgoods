using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShiftGoods
{
    public sealed class GameFlow : MonoBehaviour
    {
        public const string MenuScene = "MainMenu";
        public const string IntroLevel = "L0";
        public const string FirstLevel = "L1";
        public const string SecondLevel = "L2";
        public const string ThirdLevel = "L3";
        public const string EndingScene = "Ending";

        [SerializeField, Min(1)] private float firstLevelSeconds = 60f;
        [SerializeField, Min(1)] private float secondLevelSeconds = 60f;
        [SerializeField, Min(1)] private float thirdLevelSeconds = 60f;
        [SerializeField, Min(1)] private float menuFramesPerSecond = 30f;
        [SerializeField, Min(1)] private float transitionFramesPerSecond = 30f;
        [SerializeField, Min(0.35f)] private float completionSeconds = 1.65f;
        [SerializeField] private string engineer = "Ristar Wu";
        [SerializeField] private string gameDesignArt = "Ariel Zhang";
        [SerializeField] private string levelDesignVfx = "Jingdan Wang";
        [SerializeField] private string gameDesignModeling = "Lingxiao Dong";
        [SerializeField] private Texture2D[] menuFrames;
        [SerializeField] private Texture2D[] transitionFrames;
        [SerializeField] private Texture2D logo;
        [SerializeField] private Texture2D startButton;
        [SerializeField] private Texture2D creditsButton;
        [SerializeField] private Texture2D optionsButton;
        [SerializeField] private Texture2D quitButton;
        [SerializeField] private Texture2D completionArt;
        [SerializeField] private Texture2D nextLevelButton;
        [SerializeField] private Texture2D tutorArt;
        [SerializeField] private Texture2D failureArt;
        [SerializeField] private Texture2D failureHomeButton;
        [SerializeField] private Texture2D failureRetryButton;
        [SerializeField] private Texture2D[] scoreDigits;
        [SerializeField] private GameObject countdownClockPrefab;
        [SerializeField] private Vector3 firstLevelClockPosition = new Vector3(-3.05f, 0.25f, -1.94f);
        [SerializeField] private Vector3 secondLevelClockPosition = new Vector3(-15.64f, 1.12f, -4.35f);
        [SerializeField] private Vector3 thirdLevelClockPosition = new Vector3(-3.05f, 0.25f, -1.94f);

        private enum Panel { Main, Credits, Options, Quit }
        private const string MasterVolume = "ShiftGoods.MasterVolume";
        private static readonly Rect Display = new Rect(0f, 0f, 1920f, 1080f);
        private static readonly Color Navy = new Color(0.035f, 0.035f, 0.21f);
        private static readonly Color TextColor = new Color(0.94f, 0.96f, 1f);
        private static readonly Color Cyan = new Color(0.49f, 0.97f, 1f);

        private string sceneName;
        private float roundDuration;
        private float remaining;
        private float menuElapsed;
        private float completedAt;
        private int transitionFrame = -1;
        private bool navigating;
        private bool roundActive;
        private bool showCompletion;
        private bool showFailure;
        private bool showTutorial;
        private bool pendingTutorial;
        private bool nextLevelRequested;
        private enum FailureChoice { None, Home, Retry }
        private FailureChoice failureChoice;
        private Panel panel;
        private readonly List<PossessionController> pausedPlayers = new List<PossessionController>();
        private GUIStyle heading;
        private GUIStyle label;
        private GUIStyle timer;
        private GUIStyle volumeTrack;
        private GUIStyle volumeThumb;
        private Texture2D menuShade;
        private 倒计时钟表 countdownClock;
        private CheckoutZone checkout;
        private LevelScoreGoals scoreGoals;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.name != MenuScene && scene.name != EndingScene && scene.name != IntroLevel
                && scene.name != FirstLevel && scene.name != SecondLevel && scene.name != ThirdLevel)
                return;
            GameFlow prefab = Resources.Load<GameObject>("SpaceSnatcherFlow")?.GetComponent<GameFlow>();
            if (prefab != null)
                Instantiate(prefab).OnSceneLoaded(scene, LoadSceneMode.Single);
        }

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
            AudioListener.volume = PlayerPrefs.GetFloat(MasterVolume, 1f);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (menuShade != null)
                Destroy(menuShade);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
                return;

            sceneName = scene.name;
            panel = Panel.Main;
            menuElapsed = 0f;
            showCompletion = false;
            showFailure = false;
            nextLevelRequested = false;
            failureChoice = FailureChoice.None;
            bool levelScene = sceneName == FirstLevel || sceneName == SecondLevel || sceneName == ThirdLevel;
            showTutorial = pendingTutorial && sceneName == FirstLevel;
            pendingTutorial = false;
            roundActive = levelScene && !showTutorial;
            roundDuration = levelScene ? Mathf.Max(1f, LevelSeconds(sceneName)) : 0f;
            remaining = roundDuration;
            BindScoreGoals();
            BindRoundClock(scene);
            BindCheckout(scene);
            if (showTutorial)
            {
                PausePlayers();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (roundActive && navigating)
            {
                PausePlayers();
            }

            if (!roundActive && !showTutorial
                && (sceneName == MenuScene || sceneName == EndingScene || sceneName == IntroLevel))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public void FinishIntro()
        {
            if (navigating)
                return;
            if (!Application.CanStreamedLevelBeLoaded(FirstLevel))
            {
                Debug.LogError($"Cannot load {FirstLevel}. Enable it in the build scene list.");
                return;
            }
            pendingTutorial = true;
            StartCoroutine(LoadWithoutTransition(FirstLevel));
        }

        private IEnumerator LoadWithoutTransition(string destination)
        {
            navigating = true;
            yield return SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
            navigating = false;
        }

        private void BeginRoundFromTutorial()
        {
            if (!showTutorial)
                return;

            showTutorial = false;
            roundActive = true;
            remaining = roundDuration;
            Scene scene = SceneManager.GetActiveScene();
            BindRoundClock(scene);
            BindCheckout(scene);
            foreach (var player in pausedPlayers)
                if (player != null)
                    player.enabled = true;
            pausedPlayers.Clear();
        }

        private float LevelSeconds(string level)
        {
            if (level == FirstLevel) return firstLevelSeconds;
            if (level == SecondLevel) return secondLevelSeconds;
            return thirdLevelSeconds;
        }

        private void BindScoreGoals()
        {
            scoreGoals = FindFirstObjectByType<LevelScoreGoals>();
        }

        private int WinScoreForCurrentLevel()
        {
            if (scoreGoals != null)
                return scoreGoals.RequiredScore;
            if (sceneName == FirstLevel) return 20;
            if (sceneName == SecondLevel) return 30;
            if (sceneName == ThirdLevel) return 40;
            return 0;
        }

        private static string NextLevelAfter(string level)
        {
            if (level == FirstLevel)
                return SecondLevel;
            if (level == SecondLevel && Application.CanStreamedLevelBeLoaded(ThirdLevel))
                return ThirdLevel;
            return EndingScene;
        }

        private void BindCheckout(Scene scene)
        {
            checkout = null;
            if (!roundActive)
                return;

            // Levels can contain duplicate CheckoutZone components; keep the one that is
            // actively scoring so the HUD matches the counter TextMesh.
            CheckoutZone[] zones = FindObjectsByType<CheckoutZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                CheckoutZone zone = zones[i];
                if (zone == null || !zone.isActiveAndEnabled)
                    continue;
                if (checkout == null || zone.Score > checkout.Score)
                    checkout = zone;
            }
        }

        private int CurrentScore()
        {
            int score = 0;
            CheckoutZone[] zones = FindObjectsByType<CheckoutZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                CheckoutZone zone = zones[i];
                if (zone != null && zone.isActiveAndEnabled)
                    score = Mathf.Max(score, zone.Score);
            }
            return score;
        }

        private void BindRoundClock(Scene scene)
        {
            countdownClock = null;
            if (!roundActive)
                return;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                countdownClock = root.GetComponentInChildren<倒计时钟表>();
                if (countdownClock)
                    break;
            }

            if (!countdownClock && countdownClockPrefab)
            {
                Vector3 position = sceneName == FirstLevel ? firstLevelClockPosition
                    : sceneName == SecondLevel ? secondLevelClockPosition
                    : thirdLevelClockPosition;
                GameObject clock = Instantiate(countdownClockPrefab, position, Quaternion.identity);
                SceneManager.MoveGameObjectToScene(clock, scene);
                clock.transform.localScale *= 0.55f;
                countdownClock = clock.GetComponent<倒计时钟表>();
            }

            if (countdownClock)
                countdownClock.SetTime(remaining, roundDuration);
        }

        private void Update()
        {
            menuElapsed += Time.unscaledDeltaTime;
            if (navigating)
                return;

            if (sceneName == MenuScene && panel != Panel.Main && Input.GetKeyDown(KeyCode.Escape))
                ClosePanel();

            if (!roundActive)
                return;

            remaining = Mathf.Max(0f, remaining - Time.deltaTime);
            if (countdownClock)
                countdownClock.SetTime(remaining, roundDuration);
            if (remaining <= 0f)
                EndRoundByScore();
        }

        private void EndRoundByScore()
        {
            roundActive = false;
            int score = CurrentScore();
            int goal = WinScoreForCurrentLevel();
            if (score >= goal)
                GoTo(NextLevelAfter(sceneName), true);
            else
                StartCoroutine(ShowFailedGameOver());
        }

        private IEnumerator ShowFailedGameOver()
        {
            if (navigating)
                yield break;

            navigating = true;
            float originalTimeScale = Time.timeScale;
            PausePlayers();
            Time.timeScale = 0f;
            showFailure = true;
            failureChoice = FailureChoice.None;
            completedAt = Time.unscaledTime;
            MUSIC.PlayFailureSound();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            while (failureChoice == FailureChoice.None)
                yield return null;
            showFailure = false;

            string destination = failureChoice == FailureChoice.Retry ? sceneName : MenuScene;
            int count = transitionFrames?.Length ?? 0;
            int middle = count / 2;
            yield return AnimateTransition(0, middle);
            var load = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
            yield return load;
            yield return AnimateTransition(middle, count);
            transitionFrame = -1;
            Time.timeScale = originalTimeScale;
            foreach (var player in pausedPlayers)
                if (player != null)
                    player.enabled = true;
            pausedPlayers.Clear();
            navigating = false;
        }

        private void GoTo(string destination, bool completed = false)
        {
            if (navigating)
                return;
            if (!Application.CanStreamedLevelBeLoaded(destination))
            {
                Debug.LogError($"Cannot load {destination}. Enable it in the build scene list.");
                return;
            }
            StartCoroutine(Navigate(destination, completed));
        }

        private IEnumerator Navigate(string destination, bool completed)
        {
            navigating = true;
            float originalTimeScale = Time.timeScale;
            if (completed)
            {
                PausePlayers();
                Time.timeScale = 0f;
                showCompletion = true;
                nextLevelRequested = false;
                completedAt = Time.unscaledTime;
                MUSIC.PlaySuccessSound();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                while (!nextLevelRequested)
                    yield return null;
                showCompletion = false;
            }

            int count = transitionFrames?.Length ?? 0;
            int middle = count / 2;
            yield return AnimateTransition(0, middle);
            var load = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
            yield return load;
            yield return AnimateTransition(middle, count);
            transitionFrame = -1;
            Time.timeScale = originalTimeScale;
            foreach (var player in pausedPlayers)
                if (player != null)
                    player.enabled = true;
            pausedPlayers.Clear();
            navigating = false;
        }

        private IEnumerator AnimateTransition(int first, int end)
        {
            if (first >= end)
                yield break;
            float started = Time.unscaledTime;
            float rate = Mathf.Max(1f, transitionFramesPerSecond);
            int index;
            do
            {
                index = first + Mathf.FloorToInt((Time.unscaledTime - started) * rate);
                transitionFrame = Mathf.Min(index, end - 1);
                yield return null;
            } while (index < end);
        }

        private void PausePlayers()
        {
            pausedPlayers.Clear();
            foreach (var player in FindObjectsByType<PossessionController>(FindObjectsSortMode.None))
            {
                if (!player.enabled)
                    continue;
                pausedPlayers.Add(player);
                player.enabled = false;
            }
        }

        private void ClosePanel()
        {
            if (panel == Panel.Options)
                PlayerPrefs.Save();
            panel = Panel.Main;
        }

        private void OnGUI()
        {
            bool menu = sceneName == MenuScene;
            bool ending = sceneName == EndingScene;
            if (!menu && !ending && !roundActive && !showCompletion && !showFailure
                && !showTutorial && transitionFrame < 0)
                return;

            float scale = Mathf.Min(Screen.width / Display.width, Screen.height / Display.height);
            Vector2 offset = new Vector2((Screen.width - Display.width * scale) * 0.5f,
                (Screen.height - Display.height * scale) * 0.5f);
            EnsureGui();
            Matrix4x4 matrix = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -1000;
            if (menu || ending)
                Paint(new Rect(0f, 0f, Screen.width, Screen.height), Navy);
            GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(scale, scale, 1f));

            if (menu || ending)
                DrawMenu(ending);
            if (showTutorial)
                DrawTutorial();
            if (showCompletion)
                DrawCompletion();
            if (showFailure)
                DrawFailure();
            if (roundActive && !navigating)
            {
                DrawTimer();
                DrawScore();
            }
            else if (showCompletion || showFailure)
            {
                DrawScore();
            }
            if (transitionFrame >= 0 && transitionFrames[transitionFrame] != null)
                GUI.DrawTexture(Display, transitionFrames[transitionFrame], ScaleMode.ScaleAndCrop, true);

            GUI.depth = depth;
            GUI.matrix = matrix;
        }

        private void DrawMenu(bool ending)
        {
            if (menuFrames != null && menuFrames.Length > 0)
            {
                int frame = Mathf.FloorToInt(menuElapsed * menuFramesPerSecond) % menuFrames.Length;
                Texture2D texture = menuFrames[frame];
                if (texture != null)
                    GUI.DrawTextureWithTexCoords(new Rect(20f, 20f, 1880f, 1040f), texture,
                        new Rect(0.021f, 0.147f, 0.958f, 0.706f), false);
            }

            if (ending || panel != Panel.Main)
            {
                DrawPanel(ending);
                return;
            }

            GUI.DrawTexture(new Rect(20f, 20f, 990f, 1040f), menuShade);
            DrawArt(new Rect(24f, 0f, 922f, 438f), logo);
            if (DrawButton(new Rect(100f, 327f, 795f, 245f), startButton, "START"))
            {
                if (!navigating && Application.CanStreamedLevelBeLoaded(IntroLevel))
                    StartCoroutine(LoadWithoutTransition(IntroLevel));
            }
            if (DrawButton(new Rect(411f, 538f, 440f, 210f), creditsButton, "CREDITS"))
                panel = Panel.Credits;
            if (DrawButton(new Rect(266f, 730f, 444f, 155f), optionsButton, "OPTIONS"))
                panel = Panel.Options;
            if (DrawButton(new Rect(59f, 875f, 510f, 151f), quitButton, "QUIT"))
                Quit();
        }

        private void DrawPanel(bool ending)
        {
            Paint(Display, new Color(0.022f, 0.015f, 0.1f, 0.72f));
            Paint(new Rect(462f, 185f, 996f, 710f), new Color(0.59f, 0.37f, 0.89f));
            Paint(new Rect(468f, 191f, 984f, 698f), new Color(0.075f, 0.045f, 0.20f));
            if (ending)
                DrawArt(new Rect(585f, 219f, 750f, 219f), logo);

            if (panel == Panel.Options && !ending)
            {
                GUI.Label(new Rect(510f, 265f, 900f, 90f), "OPTIONS", heading);
                GUI.Label(new Rect(510f, 399f, 900f, 70f), $"MASTER VOLUME  {Mathf.RoundToInt(AudioListener.volume * 100)}%", label);
                var control = new Rect(620f, 501f, 680f, 42f);
                float volume = GUI.HorizontalSlider(control, AudioListener.volume, 0f, 1f, volumeTrack, volumeThumb);
                float left = control.x + 17f;
                float width = control.width - 34f;
                float top = control.center.y;
                Paint(new Rect(left, top - 6f, width, 12f), new Color(0.28f, 0.19f, 0.58f));
                Paint(new Rect(left, top - 6f, width * volume, 12f), Cyan);
                Paint(new Rect(left + width * volume - 13f, top - 13f, 26f, 26f), TextColor);
                if (volume != AudioListener.volume)
                {
                    AudioListener.volume = volume;
                    PlayerPrefs.SetFloat(MasterVolume, volume);
                }
            }
            else if (panel == Panel.Quit && !ending)
            {
                GUI.Label(new Rect(510f, 265f, 900f, 90f), "THANKS FOR PLAYING", heading);
                GUI.Label(new Rect(510f, 455f, 900f, 70f), "Close this tab to quit.", label);
            }
            else
            {
                GUI.Label(new Rect(510f, 220f, 900f, 70f),
                    ending ? "THANKS FOR PLAYING" : "CREDITS", heading);
                float y = 300f;
                DrawCredit(ref y, "ENGINEER", engineer);
                DrawCredit(ref y, "GAME DESIGN / 2D ART", gameDesignArt);
                DrawCredit(ref y, "LEVEL DESIGN / VFX", levelDesignVfx);
                DrawCredit(ref y, "GAME DESIGN / MODELING", gameDesignModeling);
            }

            if (DrawButton(new Rect(760f, 800f, 400f, 70f), null, ending ? "MAIN MENU" : "BACK"))
            {
                if (ending) GoTo(MenuScene);
                else ClosePanel();
            }
        }

        private void DrawCredit(ref float y, string role, string name)
        {
            GUI.Label(new Rect(510f, y, 900f, 36f), role, label);
            y += 34f;
            GUI.Label(new Rect(510f, y, 900f, 48f), name, heading);
            y += 58f;
        }

        private void DrawTimer()
        {
            int seconds = Mathf.CeilToInt(remaining);
            var rect = new Rect(856f, 24f, 208f, 70f);
            Paint(rect, new Color(0.04f, 0.035f, 0.16f, 0.84f));
            timer.normal.textColor = seconds <= 10 ? new Color(1f, 0.52f, 0.70f) : Cyan;
            GUI.Label(rect, $"{seconds / 60:00}:{seconds % 60:00}", timer);
        }

        private void DrawScore()
        {
            if (scoreDigits == null || scoreDigits.Length < 10)
                return;

            int score = CurrentScore();
            string text = score.ToString();
            const float digitHeight = 92f;
            const float overlap = 10f;
            float totalWidth = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                Texture2D digit = scoreDigits[text[i] - '0'];
                if (digit == null)
                    continue;
                float width = digitHeight * digit.width / Mathf.Max(1, digit.height);
                totalWidth += width - (i > 0 ? overlap : 0f);
            }

            float x = Display.width - 36f - totalWidth;
            const float y = 18f;
            for (int i = 0; i < text.Length; i++)
            {
                Texture2D digit = scoreDigits[text[i] - '0'];
                if (digit == null)
                    continue;
                float width = digitHeight * digit.width / Mathf.Max(1, digit.height);
                GUI.DrawTexture(new Rect(x, y, width, digitHeight), digit, ScaleMode.ScaleToFit, true);
                x += width - overlap;
            }
        }

        private void DrawTutorial()
        {
            Paint(Display, new Color(0.03f, 0.015f, 0.13f, 0.72f));

            const float artW = 1100f;
            const float artH = 720f;
            float artX = 960f - artW * 0.5f;
            const float artY = 36f;
            if (tutorArt != null)
                DrawArt(new Rect(artX, artY, artW, artH), tutorArt);
            else
                GUI.Label(new Rect(artX, artY, artW, artH), "TUTORIAL", heading);

            const float buttonWidth = 560f;
            const float buttonHeight = 160f;
            float buttonY = Mathf.Min(artY + artH + 4f, Display.height - buttonHeight - 16f);
            var startRect = new Rect(960f - buttonWidth * 0.5f, buttonY, buttonWidth, buttonHeight);
            if (DrawButton(startRect, startButton, "START", true))
                BeginRoundFromTutorial();
        }

        private void DrawCompletion()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - completedAt) / 0.30f);
            float size = Mathf.SmoothStep(0.55f, 1f, t);
            Paint(Display, new Color(0.03f, 0.015f, 0.13f, 0.57f * t));

            float artW = 980f * size;
            float artH = 650f * size;
            float artX = 960f - artW * 0.5f;
            float artY = 40f + (1f - size) * 50f;
            if (completionArt != null)
                DrawArt(new Rect(artX, artY, artW, artH), completionArt);
            else
                GUI.Label(new Rect(artX, artY, artW, artH), "CONGRATULATIONS!", heading);

            if (t < 0.85f)
                return;

            const float buttonWidth = 560f;
            const float buttonHeight = 150f;
            float buttonY = Mathf.Min(artY + artH + 8f, Display.height - buttonHeight - 20f);
            var nextRect = new Rect(960f - buttonWidth * 0.5f, buttonY, buttonWidth, buttonHeight);
            if (DrawButton(nextRect, nextLevelButton, "NEXT LEVEL", true))
                nextLevelRequested = true;
        }

        private void DrawFailure()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - completedAt) / 0.30f);
            float size = Mathf.SmoothStep(0.55f, 1f, t);
            Paint(Display, new Color(0.03f, 0.015f, 0.13f, 0.57f * t));

            const float buttonWidth = 400f;
            const float buttonHeight = 112f;
            const float gap = 40f;
            const float buttonGap = 12f;

            float artW = 920f * size;
            float artH = 600f * size;
            float artX = 960f - artW * 0.5f;
            float artY = 16f + (1f - size) * 40f;
            if (failureArt != null)
                DrawArt(new Rect(artX, artY, artW, artH), failureArt);
            else
                GUI.Label(new Rect(artX, artY, artW, artH), "FAILED!", heading);

            if (t < 0.85f)
                return;

            float buttonsTop = Mathf.Min(artY + artH + buttonGap, Display.height - buttonHeight - 20f);
            float pairWidth = buttonWidth * 2f + gap;
            float homeX = 960f - pairWidth * 0.5f;
            var homeRect = new Rect(homeX, buttonsTop, buttonWidth, buttonHeight);
            var retryRect = new Rect(homeX + buttonWidth + gap, buttonsTop, buttonWidth, buttonHeight);

            if (DrawButton(homeRect, failureHomeButton, "HOME", true))
                failureChoice = FailureChoice.Home;
            if (DrawButton(retryRect, failureRetryButton, "RETRY", true))
                failureChoice = FailureChoice.Retry;
        }

        private bool DrawButton(Rect rect, Texture2D image, string text, bool forceInteractable = false)
        {
            bool interactable = forceInteractable || !navigating;
            bool hover = interactable && rect.Contains(Event.current.mousePosition);
            Matrix4x4 previousMatrix = GUI.matrix;
            if (hover && image != null)
            {
                Vector2 pivot = rect.center;
                float hoverScale = forceInteractable ? 1.14f : 1.1f;
                float hoverTilt = forceInteractable ? 0f
                    : ((Mathf.FloorToInt(rect.y * 0.01f) & 1) == 0 ? -4.5f : 4.5f);
                GUI.matrix = previousMatrix
                    * Matrix4x4.TRS(pivot, Quaternion.identity, Vector3.one)
                    * Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, hoverTilt), Vector3.one * hoverScale)
                    * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
            }

            if (image != null)
            {
                Color previous = GUI.color;
                GUI.color = hover ? Color.white : new Color(0.96f, 0.96f, 1f);
                DrawArt(rect, image);
                GUI.color = previous;
            }
            else
            {
                Paint(rect, hover ? new Color(0.43f, 0.32f, 0.75f) : new Color(0.28f, 0.19f, 0.58f));
                GUI.Label(rect, text, label);
            }

            GUI.matrix = previousMatrix;
            bool clicked = interactable && GUI.Button(rect, GUIContent.none, GUIStyle.none);
            if (clicked)
                MUSIC.PlayButtonSound();
            return clicked;
        }

        private static void DrawArt(Rect rect, Texture2D texture)
        {
            if (texture != null)
                GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, true);
        }

        private static void Paint(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void EnsureGui()
        {
            if (heading != null)
                return;
            heading = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 58, fontStyle = FontStyle.Bold };
            heading.normal.textColor = TextColor;
            label = new GUIStyle(heading) { fontSize = 36 };
            label.normal.textColor = Cyan;
            timer = new GUIStyle(label) { fontSize = 46 };
            volumeTrack = new GUIStyle(GUIStyle.none) { fixedHeight = 42f };
            volumeThumb = new GUIStyle(GUIStyle.none) { fixedWidth = 34f, fixedHeight = 34f };
            menuShade = new Texture2D(256, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < menuShade.height; y++)
            for (int x = 0; x < menuShade.width; x++)
            {
                float fade = 1f - Mathf.SmoothStep(0.42f, 1f, x / 255f);
                menuShade.SetPixel(x, y, new Color(0.055f, 0.035f, 0.25f, 0.84f * fade));
            }
            menuShade.Apply(false, true);
        }

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_WEBGL
            panel = Panel.Quit;
#else
            Application.Quit();
#endif
        }
    }
}

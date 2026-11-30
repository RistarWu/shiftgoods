using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    public sealed class MUSIC : MonoBehaviour
    {
        public static MUSIC Instance { get; private set; }

        [SerializeField] private AudioClip startpageMusic;
        [SerializeField] private AudioClip l0Music;
        [SerializeField] private AudioClip bgMusic;
        [SerializeField] private AudioClip buttonSfx;
        [SerializeField] private AudioClip checkoutSfx;
        [SerializeField] private AudioClip successSfx;
        [SerializeField] private AudioClip failureSfx;
        [SerializeField] private AudioClip drinkLoop;
        [SerializeField] private AudioClip fanLoop;
        [SerializeField] private AudioClip ufoLoop;
        [SerializeField] private AudioClip vacuumLoop;
        [SerializeField] private AudioClip shotSfx;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.7f;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 1f;

        private AudioSource musicSource;
        private AudioSource sfxSource;
        private AudioSource drinkSource;
        private AudioSource fanSource;
        private AudioSource ufoSource;
        private AudioSource vacuumSource;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            musicSource = gameObject.AddComponent<AudioSource>();
            ConfigureMusicSource(musicSource);

            sfxSource = gameObject.AddComponent<AudioSource>();
            ConfigureSfxSource(sfxSource);

            drinkSource = gameObject.AddComponent<AudioSource>();
            ConfigureLoopSource(drinkSource);

            fanSource = gameObject.AddComponent<AudioSource>();
            ConfigureLoopSource(fanSource);

            ufoSource = gameObject.AddComponent<AudioSource>();
            ConfigureLoopSource(ufoSource);

            vacuumSource = gameObject.AddComponent<AudioSource>();
            ConfigureLoopSource(vacuumSource);

            SceneManager.sceneLoaded += OnSceneLoaded;
            PlayBgmForScene(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this)
                Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
                return;
            SetDrinkLoop(false);
            SetFanLoop(false);
            SetLoop(ufoSource, ufoLoop, false);
            SetLoop(vacuumSource, vacuumLoop, false);
            PlayBgmForScene(scene.name);
        }

        public void PlayBgmForScene(string sceneName)
        {
            if (musicSource == null)
                return;

            EnsureAudioListener();

            AudioClip clip = ResolveBgm(sceneName);
            if (clip == null)
            {
                musicSource.Stop();
                musicSource.clip = null;
                return;
            }

            if (musicSource.clip == clip && musicSource.isPlaying)
            {
                ConfigureMusicSource(musicSource);
                return;
            }

            musicSource.Stop();
            musicSource.clip = clip;
            ConfigureMusicSource(musicSource);
            musicSource.Play();
        }

        public void PlayButton()
        {
            PlayOneShot(buttonSfx);
        }

        public void PlayCheckout()
        {
            PlayOneShot(checkoutSfx);
        }

        public void PlaySuccess()
        {
            PlayOneShot(successSfx);
        }

        public void PlayFailure()
        {
            PlayOneShot(failureSfx);
        }

        public void SetDrinkLoop(bool playing)
        {
            SetLoop(drinkSource, drinkLoop, playing);
        }

        public void SetFanLoop(bool playing)
        {
            SetLoop(fanSource, fanLoop, playing);
        }

        public static void PlayButtonSound()
        {
            Instance?.PlayButton();
        }

        public static void PlayCheckoutSound()
        {
            Instance?.PlayCheckout();
        }

        public static void PlaySuccessSound()
        {
            Instance?.PlaySuccess();
        }

        public static void PlayFailureSound()
        {
            Instance?.PlayFailure();
        }

        public static void SetDrinkSound(bool playing)
        {
            Instance?.SetDrinkLoop(playing);
        }

        public static void SetFanSound(bool playing)
        {
            Instance?.SetFanLoop(playing);
        }

        public static void SetUfoSound(bool playing)
        {
            if (Instance != null)
                Instance.SetLoop(Instance.ufoSource, Instance.ufoLoop, playing);
        }

        public static void SetVacuumSound(bool playing)
        {
            if (Instance != null)
                Instance.SetLoop(Instance.vacuumSource, Instance.vacuumLoop, playing);
        }

        public static void PlayShotSound()
        {
            if (Instance != null)
                Instance.PlayOneShot(Instance.shotSfx);
        }

        private void PlayOneShot(AudioClip clip)
        {
            if (clip == null || sfxSource == null)
                return;
            ConfigureSfxSource(sfxSource);
            sfxSource.PlayOneShot(clip, sfxVolume);
        }

        private void SetLoop(AudioSource source, AudioClip clip, bool playing)
        {
            if (source == null)
                return;

            if (!playing || clip == null)
            {
                if (source.isPlaying)
                    source.Stop();
                source.clip = null;
                return;
            }

            ConfigureLoopSource(source);
            if (source.clip == clip && source.isPlaying)
                return;

            source.clip = clip;
            source.loop = true;
            source.Play();
        }

        private static void EnsureAudioListener()
        {
            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i].enabled)
                    return;
            }

            Camera camera = Camera.main;
            if (camera == null)
                camera = FindFirstObjectByType<Camera>();
            if (camera == null)
                return;

            AudioListener listener = camera.GetComponent<AudioListener>();
            if (listener == null)
                listener = camera.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;
        }

        private void ConfigureMusicSource(AudioSource source)
        {
            source.playOnAwake = false;
            source.loop = true;
            source.volume = musicVolume;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
            source.bypassListenerEffects = true;
        }

        private void ConfigureSfxSource(AudioSource source)
        {
            source.playOnAwake = false;
            source.loop = false;
            source.volume = sfxVolume;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
        }

        private void ConfigureLoopSource(AudioSource source)
        {
            source.playOnAwake = false;
            source.loop = true;
            source.volume = sfxVolume;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
        }

        private AudioClip ResolveBgm(string sceneName)
        {
            if (sceneName == GameFlow.MenuScene || sceneName == GameFlow.EndingScene)
                return startpageMusic;
            if (sceneName == GameFlow.IntroLevel)
                return l0Music;
            if (sceneName == GameFlow.FirstLevel
                || sceneName == GameFlow.SecondLevel
                || sceneName == GameFlow.ThirdLevel)
                return bgMusic;
            return null;
        }
    }
}

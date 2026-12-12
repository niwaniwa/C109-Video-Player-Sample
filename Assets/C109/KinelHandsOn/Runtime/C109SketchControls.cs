using Kinel.VideoPlayer.V3.Udon.System;
using Kinel.VideoPlayer.V3.Udon.System.Component;
using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace la.niri.kinel.hanson
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class C109SketchControls : UdonSharpBehaviour
    {
        [SerializeField] private KinelPlayerController player;
        [SerializeField] private KinelAudioManager audioManager;
        [SerializeField] private VRCUrlInputField urlInput;
        [SerializeField] private Button loadButton, toggleButton, backButton, forwardButton;
        [SerializeField] private Slider volumeSlider, seekSlider;
        [SerializeField] private TMP_Text elapsedText, durationText, titleText, toggleText;
        [SerializeField] private GameObject waveMark;
        [SerializeField] private string defaultTitle = "Untitled";
        [SerializeField, Min(1f)] private float skipSeconds = 10f;

        private bool refreshing;
        private bool dragging;
        private bool seekPending;
        private float lastSeekInput;
        private float refreshAt;
        private VRCUrl seekSource;
        private string displayedSource;
        private Vector3 waveSize;

        private void Start()
        {
            if (waveMark != null) waveSize = waveMark.transform.localScale;
        }

        private void OnDisable()
        {
            dragging = false;
            seekPending = false;
        }

        private void Update()
        {
            if (player == null) return;
            if (seekPending && !dragging && Time.unscaledTime >= lastSeekInput + 0.15f)
                CommitSeek();

            if (Time.unscaledTime < refreshAt) return;
            refreshAt = Time.unscaledTime + 0.15f;
            RefreshPanel();
        }

        private bool CanOperate()
        {
            return player != null && (!player.IsLock || player.CanOperate(Networking.LocalPlayer));
        }

        public void SubmitUrl()
        {
            if (!CanOperate() || urlInput == null) return;
            VRCUrl url = urlInput.GetUrl();
            if (VRCUrl.IsNullOrEmpty(url)) return;
            seekPending = false;
            player.LoadUrl(url);
            urlInput.SetUrl(VRCUrl.Empty);
        }

        public void TogglePlayback()
        {
            if (!CanOperate() || VRCUrl.IsNullOrEmpty(player.GetPlayingUrl())) return;
            if (player.IsPaused()) player.NowSelectedMediaModule.Play();
            else if (player.IsPlaying()) player.NowSelectedMediaModule.Pause();
        }

        public void ChangeVolume()
        {
            if (refreshing || audioManager == null || volumeSlider == null) return;
            audioManager.MasterVolume = volumeSlider.normalizedValue;
        }

        public void SkipBack()
        {
            Skip(-skipSeconds);
        }

        public void SkipForward()
        {
            Skip(skipSeconds);
        }

        private bool CanSeek(float duration)
        {
            return duration > 0f && !float.IsInfinity(duration) && (player.IsPlaying() || player.IsPaused()) && CanOperate();
        }

        private void Skip(float seconds)
        {
            if (player == null) return;
            float duration = player.GetDuration();
            if (!CanSeek(duration)) return;
            seekPending = false;
            SetPlayhead(Mathf.Clamp(player.GetTime() + seconds, 0f, duration));
        }

        public void BeginSeekDrag()
        {
            dragging = true;
        }

        public void ChangeSeek()
        {
            if (refreshing || seekSlider == null || player == null) return;
            if (!seekPending) seekSource = player.GetPlayingUrl();
            seekPending = true;
            lastSeekInput = Time.unscaledTime;
        }

        public void EndSeekDrag()
        {
            dragging = false;
            if (seekPending) CommitSeek();
        }

        private void CommitSeek()
        {
            seekPending = false;
            if (VRCUrl.IsNullOrEmpty(seekSource) || !seekSource.Equals(player.GetPlayingUrl())) return;
            float duration = player.GetDuration();
            if (CanSeek(duration)) SetPlayhead(seekSlider.normalizedValue * duration);
        }

        private void SetPlayhead(float time)
        {
            player.SetTime(time);
            // KineL's stock controls notify its sync listeners after setting local time.
            player.OnKinelSeek(time);
        }

        private void RefreshPanel()
        {
            bool paused = player.IsPaused();
            bool playing = !paused && player.IsPlaying();
            bool active = playing || paused;
            float duration = active ? player.GetDuration() : 0f;
            bool finite = duration > 0f && !float.IsInfinity(duration);
            float elapsed = active ? player.GetTime() : 0f;
            bool allowed = CanOperate();

            // Slider.value triggers UnityEvents even for programmatic changes.
            refreshing = true;
            if (seekSlider != null)
            {
                seekSlider.interactable = finite && allowed;
                if (seekPending && finite) elapsed = seekSlider.normalizedValue * duration;
                else if (!dragging) seekSlider.normalizedValue = finite ? elapsed / duration : 0f;
            }
            if (volumeSlider != null && audioManager != null)
                volumeSlider.normalizedValue = audioManager.MasterVolume;
            refreshing = false;

            if (loadButton != null) loadButton.interactable = allowed;
            if (toggleButton != null) toggleButton.interactable = allowed && active;
            if (backButton != null) backButton.interactable = allowed && finite;
            if (forwardButton != null) forwardButton.interactable = allowed && finite;
            if (toggleText != null) toggleText.text = playing ? "II" : "Play";
            if (elapsedText != null) elapsedText.text = Clock(elapsed);
            if (durationText != null) durationText.text = float.IsInfinity(duration) ? "LIVE" : Clock(duration);
            if (titleText != null) RefreshTitle();
            if (waveMark != null)
            {
                if (waveMark.activeSelf != playing) waveMark.SetActive(playing);
                if (playing)
                    waveMark.transform.localScale = waveSize * (1f + 0.045f * Mathf.Sin(Time.time * 4f));
            }
        }

        private void RefreshTitle()
        {
            VRCUrl url = player.GetPlayingUrl();
            string source = VRCUrl.IsNullOrEmpty(url) ? "" : url.Get();
            if (source == displayedSource) return;
            displayedSource = source;
            // A direct media file can identify itself without fetching host metadata.
            string path = source;
            int query = path.IndexOf('?');
            if (query >= 0) path = path.Substring(0, query);
            int fragment = path.IndexOf('#');
            if (fragment >= 0) path = path.Substring(0, fragment);
            int slash = path.LastIndexOf('/');
            string file = path.Substring(slash + 1);
            int dot = file.LastIndexOf('.');
            string ext = dot < 0 ? "" : file.Substring(dot + 1).ToLowerInvariant();
            bool known = ext == "mp4" || ext == "mp3" || ext == "m4a" || ext == "ogg" || ext == "wav" || ext == "webm";
            titleText.text = known && dot > 0 ? file.Substring(0, dot).Replace("%20", " ") : defaultTitle;
        }

        private string Clock(float seconds)
        {
            if (seconds <= 0f || float.IsNaN(seconds) || float.IsInfinity(seconds)) return "0:00";
            int whole = Mathf.FloorToInt(seconds);
            return (whole / 60).ToString() + ":" + (whole % 60).ToString("00");
        }
    }
}

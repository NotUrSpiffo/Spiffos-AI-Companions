using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace OfflineCompanionsAI
{
    /// <summary>
    /// Cliente y reproductor de voz Text-to-Speech (TTS), independiente del proveedor LLM.
    /// Soporta Player2, APIs compatibles con OpenAI, ElevenLabs, servidores locales (Kokoro, Piper, AllTalk, etc.)
    /// y síntesis local integrada de Windows.
    /// </summary>
    public sealed class TtsClient
    {
        private const int MaxQueued = 4;
        private const float ErrorCooldownSeconds = 30f;
        private const string AudioObjectName = "SpiffoTtsAudio";
        private static readonly MethodInfo AudioClipSetData = typeof(AudioClip).GetMethod("SetData", new[] { typeof(float[]), typeof(int) });

        private sealed class SpeechRequest
        {
            public Component Target;
            public string CompanionId;
            public string CompanionName;
            public string Text;
            public string VoiceOverride;
            public bool IsFemale;
            public string Language;
        }

        private readonly MonoBehaviour _host;
        private readonly ModSettings _settings;
        private readonly Action<string> _notify;
        private readonly Queue<SpeechRequest> _queue = new Queue<SpeechRequest>();
        private readonly List<TtsVoiceInfo> _availableVoices = new List<TtsVoiceInfo>();

        private Coroutine _worker;
        private AudioSource _activeSource;
        private AudioClip _activeClip;
        private bool _voicesAttempted;
        private float _nextErrorNoticeAt;

        public IList<TtsVoiceInfo> AvailableVoices => _availableVoices;

        public TtsClient(MonoBehaviour host, ModSettings settings, Action<string> notify)
        {
            _host = host;
            _settings = settings;
            _notify = notify;
        }

        public void OnProviderChanged()
        {
            _availableVoices.Clear();
            _voicesAttempted = false;
            if (_settings.TtsEnabled.Value) RefreshVoices();
        }

        public void RefreshVoices()
        {
            if (_host == null) return;
            _voicesAttempted = false;
            _host.StartCoroutine(EnsureVoicesLoadedCoroutine(_settings.TtsProvider.Value));
        }

        public void Speak(Component target, string companionId, string companionName, string text, string voiceOverride, bool isFemale, string language, bool force = false)
        {
            if (_host == null || (!force && !_settings.TtsEnabled.Value)) return;
            string clean = TtsProtocol.SanitizeForSpeech(text);
            if (clean == null) return;

            while (_queue.Count >= MaxQueued) _queue.Dequeue();
            _queue.Enqueue(new SpeechRequest
            {
                Target = target,
                CompanionId = companionId ?? "",
                CompanionName = companionName ?? "",
                Text = clean,
                VoiceOverride = voiceOverride ?? "",
                IsFemale = isFemale,
                Language = language ?? ""
            });

            if (_worker == null) _worker = _host.StartCoroutine(ProcessQueue());
        }

        public void StopAll()
        {
            _queue.Clear();
            if (_worker != null && _host != null)
            {
                _host.StopCoroutine(_worker);
                _worker = null;
            }
            StopPlayback();
        }

        private void StopPlayback()
        {
            if (_activeSource != null)
            {
                _activeSource.Stop();
                _activeSource.clip = null;
                _activeSource = null;
            }
            if (_activeClip != null)
            {
                UnityEngine.Object.Destroy(_activeClip);
                _activeClip = null;
            }
        }

        private IEnumerator ProcessQueue()
        {
            try
            {
                while (_queue.Count > 0)
                {
                    SpeechRequest req = _queue.Dequeue();
                    TtsProvider provider = _settings.TtsProvider.Value;

                    if (!_voicesAttempted && (provider == TtsProvider.Player2 || provider == TtsProvider.Local))
                    {
                        yield return EnsureVoicesLoadedCoroutine(provider);
                    }

                    string voice = TtsProtocol.ResolveVoice(
                        provider,
                        req.VoiceOverride,
                        _settings.TtsVoice.Value,
                        req.CompanionId,
                        req.IsFemale,
                        _availableVoices,
                        req.Language);

                    if (provider == TtsProvider.Windows)
                    {
                        yield return SynthesizeWindowsCoroutine(req, voice);
                        continue;
                    }

                    string model = TtsProtocol.ResolveModel(provider, _settings.TtsModel.Value);
                    string endpoint = TtsProtocol.ResolveEndpoint(provider, _settings.TtsBaseUrl.Value, _settings.VoiceBaseUrl.Value, voice);
                    if (string.IsNullOrEmpty(endpoint)) continue;

                    string body = TtsProtocol.BuildRequestBody(
                        provider,
                        req.Text,
                        model,
                        voice,
                        _settings.TtsSpeed.Value,
                        _settings.TtsPlayer2PlayInApp.Value);

                    byte[] raw = null;
                    string contentType = null;
                    bool ok = false;

                    using (var webReq = new UnityWebRequest(endpoint, "POST"))
                    {
                        webReq.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                        webReq.downloadHandler = new DownloadHandlerBuffer();
                        webReq.timeout = _settings.TtsTimeoutSeconds.Value;
                        webReq.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                        webReq.SetRequestHeader("Accept", "audio/wav, audio/mpeg, application/json");
                        ApplyTtsAuth(webReq, provider);

                        yield return webReq.SendWebRequest();

                        if (webReq.result != UnityWebRequest.Result.Success)
                        {
                            Plugin.Log.LogWarning("[TTS] Request failed (" + provider + "): HTTP " + webReq.responseCode + " - " + webReq.error);
                            NotifyError(TtsProtocol.DescribeError(provider, webReq.responseCode, webReq.error, webReq.downloadHandler?.text));
                        }
                        else
                        {
                            ok = true;
                            raw = webReq.downloadHandler?.data;
                            contentType = webReq.GetResponseHeader("Content-Type");
                        }
                    }

                    if (!ok) continue;

                    if (provider == TtsProvider.Player2 && _settings.TtsPlayer2PlayInApp.Value)
                    {
                        float estSeconds = Mathf.Clamp(req.Text.Length / (14f * Mathf.Max(0.5f, _settings.TtsSpeed.Value)), 0.8f, 8f);
                        yield return new WaitForSecondsRealtime(estSeconds);
                        continue;
                    }

                    TtsAudioPayload payload = TtsProtocol.ParseResponse(provider, raw, contentType);
                    if (payload == null)
                    {
                        Plugin.Log.LogWarning("[TTS] Empty or unrecognized audio payload from " + provider + ".");
                        NotifyError(ModLang.Pick(
                            "El servicio de voz TTS no devolvió un audio válido.",
                            "The TTS service did not return valid audio.",
                            "Сервис озвучки TTS не вернул корректный звук."));
                        continue;
                    }

                    yield return PlayPayloadCoroutine(req.Target, payload);
                }
            }
            finally
            {
                _worker = null;
            }
        }

        private IEnumerator EnsureVoicesLoadedCoroutine(TtsProvider provider)
        {
            _voicesAttempted = true;
            string url = TtsProtocol.ResolveVoicesEndpoint(provider, _settings.TtsBaseUrl.Value, _settings.VoiceBaseUrl.Value);
            if (string.IsNullOrEmpty(url)) yield break;

            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 4;
                ApplyTtsAuth(req, provider);
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;

                List<TtsVoiceInfo> parsed = TtsProtocol.ParseVoices(req.downloadHandler?.text);
                if (parsed.Count > 0)
                {
                    _availableVoices.Clear();
                    _availableVoices.AddRange(parsed);
                    Plugin.Log.LogInfo("[TTS] Loaded " + _availableVoices.Count + " voices from " + provider + ".");
                }
            }
        }

        private void ApplyTtsAuth(UnityWebRequest req, TtsProvider provider)
        {
            if (provider == TtsProvider.Player2)
            {
                req.SetRequestHeader("player2-game-key", ModSettings.GameKey);
            }
            string key = _settings.TtsApiKey.Value;
            if (string.IsNullOrWhiteSpace(key)) return;

            if (provider == TtsProvider.ElevenLabs)
            {
                req.SetRequestHeader("xi-api-key", key.Trim());
            }
            else
            {
                req.SetRequestHeader("Authorization", "Bearer " + key.Trim());
            }
        }

        private IEnumerator PlayPayloadCoroutine(Component target, TtsAudioPayload payload)
        {
            AudioClip clip = null;
            if (payload.Format == TtsAudioFormat.Wav && AudioClipSetData != null && TtsProtocol.TryDecodeWav(payload.Bytes, out float[] samples, out int channels, out int sampleRate))
            {
                int frameCount = samples.Length / channels;
                if (frameCount > 0)
                {
                    clip = AudioClip.Create("SpiffoTts", frameCount, channels, sampleRate, false);
                    AudioClipSetData.Invoke(clip, new object[] { samples, 0 });
                }
            }

            if (clip == null)
            {
                string ext = payload.Format == TtsAudioFormat.Mp3 ? ".mp3" : (payload.Format == TtsAudioFormat.Ogg ? ".ogg" : ".wav");
                AudioType audioType = payload.Format == TtsAudioFormat.Mp3 ? AudioType.MPEG : (payload.Format == TtsAudioFormat.Ogg ? AudioType.OGGVORBIS : AudioType.WAV);
                string tempFile = Path.Combine(Path.GetTempPath(), "spiffo_tts_" + Guid.NewGuid().ToString("N") + ext);
                try
                {
                    File.WriteAllBytes(tempFile, payload.Bytes);
                    using (UnityWebRequest audioReq = UnityWebRequestMultimedia.GetAudioClip(new Uri(tempFile).AbsoluteUri, audioType))
                    {
                        audioReq.timeout = _settings.TtsTimeoutSeconds.Value;
                        yield return audioReq.SendWebRequest();
                        if (audioReq.result == UnityWebRequest.Result.Success)
                        {
                            clip = DownloadHandlerAudioClip.GetContent(audioReq);
                        }
                        else
                        {
                            Plugin.Log.LogWarning("[TTS] Unity could not decode audio (" + ext + "): " + audioReq.error);
                        }
                    }
                }
                finally
                {
                    TryDeleteFile(tempFile);
                }
            }

            if (clip != null) yield return PlayClipCoroutine(target, clip);
        }

        private IEnumerator PlayClipCoroutine(Component target, AudioClip clip)
        {
            StopPlayback();
            AudioSource source = ResolveAudioSource(target);
            if (source == null)
            {
                UnityEngine.Object.Destroy(clip);
                yield break;
            }

            _activeClip = clip;
            _activeSource = source;
            try
            {
                source.volume = Mathf.Clamp01(_settings.TtsVolume.Value);
                source.clip = clip;
                source.Play();

                float deadline = Time.realtimeSinceStartup + Mathf.Max(1f, clip.length + 1f);
                while (source != null && source.isPlaying && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
            }
            finally
            {
                StopPlayback();
            }
        }

        private AudioSource ResolveAudioSource(Component target)
        {
            bool spatial = _settings.TtsSpatialAudio.Value && target != null;
            GameObject container;
            if (spatial)
            {
                Transform existing = target.transform.Find(AudioObjectName);
                if (existing != null)
                {
                    container = existing.gameObject;
                }
                else
                {
                    container = new GameObject(AudioObjectName);
                    container.transform.SetParent(target.transform, false);
                    container.transform.localPosition = Vector3.up * 1.6f;
                }
            }
            else
            {
                Transform existing = _host.transform.Find(AudioObjectName);
                if (existing != null)
                {
                    container = existing.gameObject;
                }
                else
                {
                    container = new GameObject(AudioObjectName);
                    container.transform.SetParent(_host.transform, false);
                }
            }

            AudioSource source = container.GetComponent<AudioSource>();
            if (source == null) source = container.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.dopplerLevel = 0f;
            source.spatialBlend = spatial ? 1f : 0f;
            if (spatial)
            {
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 4f;
                source.maxDistance = Mathf.Max(25f, _settings.TalkRange.Value);
            }
            return source;
        }

        private IEnumerator SynthesizeWindowsCoroutine(SpeechRequest req, string voice)
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "spiffo_win_tts_" + Guid.NewGuid().ToString("N") + ".wav");
            int rate = Mathf.Clamp(Mathf.RoundToInt((_settings.TtsSpeed.Value - 1f) * 5f), -10, 10);
            string langPrefix = TtsProtocol.LanguagePrefix(req.Language);
            string gender = req.IsFemale ? "Female" : "Male";

            const string psScript = @"
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
try {
    $v = $env:SPIFFO_TTS_VOICE
    $selected = $false
    if ($v) {
        foreach ($iv in $s.GetInstalledVoices()) {
            if ($iv.Enabled -and ($iv.VoiceInfo.Name -eq $v -or $iv.VoiceInfo.Name.IndexOf($v, [System.StringComparison]::OrdinalIgnoreCase) -ge 0)) {
                $s.SelectVoice($iv.VoiceInfo.Name)
                $selected = $true
                break
            }
        }
    }
    if (-not $selected) {
        $g = if ($env:SPIFFO_TTS_GENDER -eq 'Female') { [System.Speech.Synthesis.VoiceGender]::Female } else { [System.Speech.Synthesis.VoiceGender]::Male }
        $lang = $env:SPIFFO_TTS_LANG
        $matched = $null
        if ($lang) {
            foreach ($iv in $s.GetInstalledVoices()) {
                if ($iv.Enabled -and $iv.VoiceInfo.Culture.TwoLetterISOLanguageName -eq $lang) {
                    if ($matched -eq $null -or $iv.VoiceInfo.Gender -eq $g) {
                        $matched = $iv.VoiceInfo.Name
                        if ($iv.VoiceInfo.Gender -eq $g) { break }
                    }
                }
            }
        }
        if ($matched) { $s.SelectVoice($matched) }
        else { try { $s.SelectVoiceByHints($g) } catch {} }
    }
    $r = 0
    if ([int]::TryParse($env:SPIFFO_TTS_RATE, [ref]$r)) { $s.Rate = [Math]::Max(-10, [Math]::Min(10, $r)) }
    $s.SetOutputToWaveFile($env:SPIFFO_TTS_OUT)
    $s.Speak($env:SPIFFO_TTS_TEXT)
} finally {
    $s.Dispose()
}";

            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
            bool done = false;
            bool success = false;
            string errorMsg = null;
            Process proc = null;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + encoded,
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardError = true
                    };
                    psi.EnvironmentVariables["SPIFFO_TTS_TEXT"] = req.Text;
                    psi.EnvironmentVariables["SPIFFO_TTS_VOICE"] = voice ?? "";
                    psi.EnvironmentVariables["SPIFFO_TTS_OUT"] = tempFile;
                    psi.EnvironmentVariables["SPIFFO_TTS_GENDER"] = gender;
                    psi.EnvironmentVariables["SPIFFO_TTS_LANG"] = langPrefix ?? "";
                    psi.EnvironmentVariables["SPIFFO_TTS_RATE"] = rate.ToString();

                    proc = Process.Start(psi);
                    if (proc == null)
                    {
                        errorMsg = "Could not start Windows TTS process.";
                        return;
                    }
                    string stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode == 0 && File.Exists(tempFile))
                    {
                        success = true;
                    }
                    else
                    {
                        errorMsg = string.IsNullOrWhiteSpace(stderr) ? ("Exit code " + proc.ExitCode) : stderr.Trim();
                    }
                }
                catch (Exception ex)
                {
                    errorMsg = ex.Message;
                }
                finally
                {
                    done = true;
                }
            });

            try
            {
                float deadline = Time.realtimeSinceStartup + _settings.TtsTimeoutSeconds.Value;
                while (!done && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                if (!done)
                {
                    try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
                    Plugin.Log.LogWarning("[TTS] Windows voice timed out.");
                    NotifyError(ModLang.Pick(
                        "La voz de Windows tardó demasiado en responder.",
                        "Windows TTS voice timed out.",
                        "Голос Windows не ответил вовремя."));
                    yield break;
                }

                if (!success)
                {
                    Plugin.Log.LogWarning("[TTS] Windows voice failed: " + (errorMsg ?? "unknown"));
                    NotifyError(ModLang.Pick(
                        "No se pudo sintetizar la voz de Windows.",
                        "Could not synthesize Windows TTS voice.",
                        "Не удалось синтезировать голос Windows."));
                    yield break;
                }

                byte[] bytes = File.ReadAllBytes(tempFile);
                var payload = new TtsAudioPayload { Bytes = bytes, Format = TtsAudioFormat.Wav };
                yield return PlayPayloadCoroutine(req.Target, payload);
            }
            finally
            {
                try { proc?.Dispose(); } catch { }
                TryDeleteFile(tempFile);
            }
        }

        private void NotifyError(string message)
        {
            if (string.IsNullOrEmpty(message) || Time.unscaledTime < _nextErrorNoticeAt) return;
            _nextErrorNoticeAt = Time.unscaledTime + ErrorCooldownSeconds;
            _notify?.Invoke(message);
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }
    }
}

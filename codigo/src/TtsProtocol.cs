using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OfflineCompanionsAI
{
    public enum TtsProvider
    {
        Player2,
        OpenAI,
        ElevenLabs,
        Local,
        Windows
    }

    public sealed class TtsVoiceInfo
    {
        public string Id = "";
        public string Name = "";
        public string Gender = "";
        public string Language = "";
    }

    public enum TtsAudioFormat
    {
        Unknown,
        Wav,
        Mp3,
        Ogg
    }

    public sealed class TtsAudioPayload
    {
        public byte[] Bytes;
        public TtsAudioFormat Format;
    }

    /// <summary>
    /// Protocolo HTTP y decodificación de audio para Text-to-Speech (TTS), independiente del modelo de diálogo.
    /// Sin tipos de Unity ni BepInEx, para poder probarlo fuera del juego en ProtocolCheck.
    /// </summary>
    public static class TtsProtocol
    {
        public const float MinSpeed = 0.5f;
        public const float MaxSpeed = 2.0f;
        public const int MaxSpeechChars = 600;

        public const string DefaultOpenAiBaseUrl = "https://api.openai.com/v1";
        public const string DefaultElevenLabsBaseUrl = "https://api.elevenlabs.io/v1";
        public const string DefaultLocalBaseUrl = "http://localhost:8880/v1";
        public const string DefaultPlayer2BaseUrl = "http://localhost:4315/v1";

        private const string DefaultOpenAiModel = "gpt-4o-mini-tts";
        private const string DefaultElevenLabsModel = "eleven_multilingual_v2";
        private const string DefaultLocalModel = "kokoro";
        private const string DefaultElevenLabsFemaleVoice = "21m00Tcm4TlvDq8ikWAM";

        private static readonly string[] OpenAiMaleVoices = { "onyx", "echo", "fable" };
        private static readonly string[] OpenAiFemaleVoices = { "nova", "shimmer", "alloy" };
        private static readonly string[] ElevenLabsMaleVoices = { "pNInz6obpgDQGcFmaJgB", "TxGEqnHWrfWFTfGW9XjX" };
        private static readonly string[] ElevenLabsFemaleVoices = { "21m00Tcm4TlvDq8ikWAM", "EXAVITQu4vr4xnSDxMaL" };

        private static readonly Regex EmoteTagRegex = new Regex(@"\[(?:GESTO|EMOTE|ЖЕСТ|ЭМОЦИЯ)\s*:[^\]]*\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex AsteriskActionRegex = new Regex(@"\*[^*]+\*", RegexOptions.Compiled);
        private static readonly Regex WhitespaceRegex = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex DataUriRegex = new Regex(@"^data:([^;]+);base64,", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static TtsProvider? ParseProvider(string text)
        {
            string a = (text ?? "").Trim().ToLowerInvariant();
            switch (a)
            {
                case "player2":
                case "p2":
                    return TtsProvider.Player2;
                case "openai":
                case "api":
                    return TtsProvider.OpenAI;
                case "elevenlabs":
                case "eleven":
                case "11labs":
                    return TtsProvider.ElevenLabs;
                case "local":
                case "kokoro":
                case "piper":
                    return TtsProvider.Local;
                case "windows":
                case "sapi":
                case "system":
                    return TtsProvider.Windows;
                default:
                    return null;
            }
        }

        public static string ProviderDisplayName(TtsProvider provider)
        {
            switch (provider)
            {
                case TtsProvider.Player2: return "Player2";
                case TtsProvider.OpenAI: return "OpenAI";
                case TtsProvider.ElevenLabs: return "ElevenLabs";
                case TtsProvider.Local: return ModLang.Pick("Local", "Local", "Локальный");
                case TtsProvider.Windows: return "Windows";
                default: return provider.ToString();
            }
        }

        /// <summary>Limpia etiquetas de gestos o narraciones entre asteriscos antes de sintetizar voz.</summary>
        public static string SanitizeForSpeech(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string cleaned = EmoteCatalog.StripTags(text);
            cleaned = EmoteTagRegex.Replace(cleaned, " ");
            cleaned = AsteriskActionRegex.Replace(cleaned, " ");
            cleaned = WhitespaceRegex.Replace(cleaned, " ").Trim();
            if (cleaned.Length == 0 || !ContainsLetterOrDigit(cleaned)) return null;
            if (cleaned.Length <= MaxSpeechChars) return cleaned;

            int cut = cleaned.LastIndexOf(' ', MaxSpeechChars);
            if (cut < MaxSpeechChars / 2) cut = MaxSpeechChars;
            return cleaned.Substring(0, cut).TrimEnd();
        }

        private static bool ContainsLetterOrDigit(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsLetterOrDigit(text[i])) return true;
            }
            return false;
        }

        public static string ResolveEndpoint(TtsProvider provider, string configuredBaseUrl, string voiceBaseUrl, string voice)
        {
            if (provider == TtsProvider.Windows) return null;

            string custom = (configuredBaseUrl ?? "").Trim().TrimEnd('/');
            if (provider == TtsProvider.Player2)
            {
                string fallback = (voiceBaseUrl ?? "").Trim().TrimEnd('/');
                string baseUrl = custom.Length > 0 ? custom : (fallback.Length > 0 ? fallback : DefaultPlayer2BaseUrl);
                return baseUrl.EndsWith("/tts/speak", StringComparison.OrdinalIgnoreCase) ? baseUrl : baseUrl + "/tts/speak";
            }
            if (provider == TtsProvider.OpenAI)
            {
                string baseUrl = custom.Length > 0 ? custom : DefaultOpenAiBaseUrl;
                return baseUrl.EndsWith("/audio/speech", StringComparison.OrdinalIgnoreCase) ? baseUrl : baseUrl + "/audio/speech";
            }
            if (provider == TtsProvider.Local)
            {
                string baseUrl = custom.Length > 0 ? custom : DefaultLocalBaseUrl;
                if (EndsWithAny(baseUrl, "/audio/speech", "/tts", "/tts-generate", "/synthesize", "/speak")) return baseUrl;
                return baseUrl + "/audio/speech";
            }
            // ElevenLabs
            string elevenBase = custom.Length > 0 ? custom : DefaultElevenLabsBaseUrl;
            if (elevenBase.IndexOf("/text-to-speech", StringComparison.OrdinalIgnoreCase) >= 0) return elevenBase;
            string targetVoice = string.IsNullOrWhiteSpace(voice) ? DefaultElevenLabsFemaleVoice : voice.Trim();
            return elevenBase + "/text-to-speech/" + Uri.EscapeDataString(targetVoice);
        }

        public static string ResolveVoicesEndpoint(TtsProvider provider, string configuredBaseUrl, string voiceBaseUrl)
        {
            string custom = (configuredBaseUrl ?? "").Trim().TrimEnd('/');
            if (provider == TtsProvider.Player2)
            {
                string fallback = (voiceBaseUrl ?? "").Trim().TrimEnd('/');
                string baseUrl = custom.Length > 0 ? custom : (fallback.Length > 0 ? fallback : DefaultPlayer2BaseUrl);
                if (baseUrl.EndsWith("/tts/speak", StringComparison.OrdinalIgnoreCase))
                {
                    baseUrl = baseUrl.Substring(0, baseUrl.Length - "/tts/speak".Length);
                }
                return baseUrl + "/tts/voices";
            }
            if (provider == TtsProvider.Local)
            {
                string baseUrl = custom.Length > 0 ? custom : DefaultLocalBaseUrl;
                if (EndsWithAny(baseUrl, "/tts-generate", "/synthesize", "/speak", "/tts")) return null;
                if (baseUrl.EndsWith("/audio/speech", StringComparison.OrdinalIgnoreCase))
                {
                    baseUrl = baseUrl.Substring(0, baseUrl.Length - "/audio/speech".Length);
                }
                return baseUrl + "/audio/voices";
            }
            return null;
        }

        private static bool EndsWithAny(string text, params string[] suffixes)
        {
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (text.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static string ResolveModel(TtsProvider provider, string configuredModel)
        {
            string custom = (configuredModel ?? "").Trim();
            if (custom.Length > 0) return custom;
            switch (provider)
            {
                case TtsProvider.OpenAI: return DefaultOpenAiModel;
                case TtsProvider.ElevenLabs: return DefaultElevenLabsModel;
                case TtsProvider.Local: return DefaultLocalModel;
                default: return "";
            }
        }

        public static string ResolveVoice(TtsProvider provider, string companionVoice, string globalVoice, string companionId, bool isFemale, IList<TtsVoiceInfo> catalog, string language)
        {
            string perCompanion = (companionVoice ?? "").Trim();
            if (perCompanion.Length > 0) return perCompanion;

            string shared = (globalVoice ?? "").Trim();
            if (shared.Length > 0) return shared;

            switch (provider)
            {
                case TtsProvider.Player2:
                    return PickFromCatalog(catalog, companionId, isFemale, language);
                case TtsProvider.OpenAI:
                case TtsProvider.Local:
                    string[] oa = isFemale ? OpenAiFemaleVoices : OpenAiMaleVoices;
                    return oa[StableIndex(companionId, oa.Length)];
                case TtsProvider.ElevenLabs:
                    string[] el = isFemale ? ElevenLabsFemaleVoices : ElevenLabsMaleVoices;
                    return el[StableIndex(companionId, el.Length)];
                case TtsProvider.Windows:
                default:
                    return "";
            }
        }

        private static string PickFromCatalog(IList<TtsVoiceInfo> catalog, string companionId, bool isFemale, string language)
        {
            if (catalog == null || catalog.Count == 0) return "";
            List<TtsVoiceInfo> pool = FilterByLanguage(catalog, language);
            if (pool.Count == 0) pool = new List<TtsVoiceInfo>(catalog);

            List<TtsVoiceInfo> gendered = FilterByGender(pool, isFemale);
            if (gendered.Count > 0) pool = gendered;

            TtsVoiceInfo chosen = pool[StableIndex(companionId, pool.Count)];
            return !string.IsNullOrEmpty(chosen.Id) ? chosen.Id : (chosen.Name ?? "");
        }

        private static List<TtsVoiceInfo> FilterByLanguage(IList<TtsVoiceInfo> catalog, string language)
        {
            string prefix = LanguagePrefix(language);
            var list = new List<TtsVoiceInfo>();
            if (string.IsNullOrEmpty(prefix)) return list;
            for (int i = 0; i < catalog.Count; i++)
            {
                TtsVoiceInfo v = catalog[i];
                if (v == null || string.IsNullOrWhiteSpace(v.Language)) continue;
                string vLang = v.Language.Trim().ToLowerInvariant();
                if (vLang == prefix || vLang.StartsWith(prefix + "-") || vLang.StartsWith(prefix + "_") || LanguagePrefix(vLang) == prefix)
                {
                    list.Add(v);
                }
            }
            return list;
        }

        private static List<TtsVoiceInfo> FilterByGender(IList<TtsVoiceInfo> catalog, bool wantFemale)
        {
            var list = new List<TtsVoiceInfo>();
            for (int i = 0; i < catalog.Count; i++)
            {
                TtsVoiceInfo v = catalog[i];
                if (v == null || string.IsNullOrWhiteSpace(v.Gender)) continue;
                string g = v.Gender.Trim().ToLowerInvariant();
                bool isFem = g == "f" || g.Contains("female") || g.Contains("woman") || g.Contains("mujer") || g.Contains("жен");
                bool isMale = !isFem && (g == "m" || g.Contains("male") || g.Contains("man") || g.Contains("hombre") || g.Contains("муж"));
                if ((wantFemale && isFem) || (!wantFemale && isMale)) list.Add(v);
            }
            return list;
        }

        public static string LanguagePrefix(string language)
        {
            string l = (language ?? "").Trim().ToLowerInvariant();
            if (l.Length == 0) return "";
            if (l == "es" || l.StartsWith("es-") || l.StartsWith("es_") || l.Contains("espa") || l.Contains("spanish") || l.Contains("испан")) return "es";
            if (l == "ru" || l.StartsWith("ru-") || l.StartsWith("ru_") || l.Contains("рус") || l.Contains("russian") || l.Contains("ruso")) return "ru";
            if (l == "en" || l.StartsWith("en-") || l.StartsWith("en_") || l.Contains("eng") || l.Contains("ingl") || l.Contains("англ")) return "en";
            int sep = l.IndexOfAny(new[] { '-', '_' });
            if (sep == 2) return l.Substring(0, 2);
            if (l.Length == 2) return l;
            return "";
        }

        public static int StableIndex(string id, int count)
        {
            if (count <= 0) return 0;
            int sum = 0;
            string s = id ?? "";
            for (int i = 0; i < s.Length; i++) sum = unchecked(sum * 31 + s[i]);
            return (sum % count + count) % count;
        }

        public static string BuildRequestBody(TtsProvider provider, string text, string model, string voice, float speed, bool player2PlayInApp)
        {
            float clamped = Math.Max(MinSpeed, Math.Min(MaxSpeed, speed));
            double roundedSpeed = Math.Round(clamped, 2);
            JObject body;
            switch (provider)
            {
                case TtsProvider.Player2:
                    body = new JObject
                    {
                        ["text"] = text ?? "",
                        ["speed"] = roundedSpeed,
                        ["play_in_app"] = player2PlayInApp
                    };
                    if (!player2PlayInApp) body["audio_format"] = "wav";
                    if (!string.IsNullOrWhiteSpace(voice)) body["voice_ids"] = new JArray(voice.Trim());
                    return body.ToString(Formatting.None);

                case TtsProvider.ElevenLabs:
                    body = new JObject
                    {
                        ["text"] = text ?? "",
                        ["model_id"] = string.IsNullOrWhiteSpace(model) ? DefaultElevenLabsModel : model.Trim(),
                        ["voice_settings"] = new JObject
                        {
                            ["stability"] = 0.5,
                            ["similarity_boost"] = 0.75,
                            ["speed"] = roundedSpeed
                        }
                    };
                    return body.ToString(Formatting.None);

                case TtsProvider.OpenAI:
                case TtsProvider.Local:
                default:
                    body = new JObject
                    {
                        ["model"] = ResolveModel(provider, model),
                        ["input"] = text ?? "",
                        ["voice"] = string.IsNullOrWhiteSpace(voice) ? "alloy" : voice.Trim(),
                        ["speed"] = roundedSpeed,
                        ["response_format"] = "wav"
                    };
                    return body.ToString(Formatting.None);
            }
        }

        public static TtsAudioFormat DetectFormat(byte[] bytes, string contentType = null)
        {
            if (bytes != null && bytes.Length >= 4)
            {
                if (bytes.Length >= 12
                    && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
                    && bytes[8] == 'W' && bytes[9] == 'A' && bytes[10] == 'V' && bytes[11] == 'E')
                {
                    return TtsAudioFormat.Wav;
                }
                if (bytes[0] == 'O' && bytes[1] == 'g' && bytes[2] == 'g' && bytes[3] == 'S')
                {
                    return TtsAudioFormat.Ogg;
                }
                if ((bytes[0] == 'I' && bytes[1] == 'D' && bytes[2] == '3')
                    || (bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0))
                {
                    return TtsAudioFormat.Mp3;
                }
            }

            string ct = (contentType ?? "").ToLowerInvariant();
            if (ct.Contains("wav")) return TtsAudioFormat.Wav;
            if (ct.Contains("ogg")) return TtsAudioFormat.Ogg;
            if (ct.Contains("mpeg") || ct.Contains("mp3")) return TtsAudioFormat.Mp3;
            return TtsAudioFormat.Unknown;
        }

        public static TtsAudioPayload ParseResponse(TtsProvider provider, byte[] rawBytes, string contentType)
        {
            if (rawBytes == null || rawBytes.Length == 0) return null;

            if (LooksLikeJsonObject(rawBytes))
            {
                try
                {
                    string jsonText = Encoding.UTF8.GetString(rawBytes);
                    JObject obj = JObject.Parse(jsonText);
                    string b64 = (obj["data"] ?? obj["audio"] ?? obj["audio_base64"])?.ToString();
                    if (string.IsNullOrWhiteSpace(b64)) return null;

                    string hint = contentType;
                    Match m = DataUriRegex.Match(b64);
                    if (m.Success)
                    {
                        hint = m.Groups[1].Value;
                        b64 = b64.Substring(m.Length);
                    }
                    byte[] decoded = Convert.FromBase64String(b64.Trim());
                    if (decoded.Length == 0) return null;
                    return new TtsAudioPayload { Bytes = decoded, Format = DetectFormat(decoded, hint) };
                }
                catch
                {
                    return null;
                }
            }

            TtsAudioFormat format = DetectFormat(rawBytes, contentType);
            if (format == TtsAudioFormat.Unknown) return null;
            return new TtsAudioPayload { Bytes = rawBytes, Format = format };
        }

        private static bool LooksLikeJsonObject(byte[] bytes)
        {
            int limit = Math.Min(bytes.Length, 32);
            for (int i = 0; i < limit; i++)
            {
                byte b = bytes[i];
                if (b == ' ' || b == '\t' || b == '\r' || b == '\n') continue;
                return b == '{';
            }
            return false;
        }

        public static List<TtsVoiceInfo> ParseVoices(string json)
        {
            var list = new List<TtsVoiceInfo>();
            if (string.IsNullOrWhiteSpace(json)) return list;
            try
            {
                JArray arr = JObject.Parse(json)["voices"] as JArray;
                if (arr == null) return list;
                foreach (JToken token in arr)
                {
                    if (token.Type == JTokenType.String)
                    {
                        string id = token.ToString().Trim();
                        if (id.Length > 0) list.Add(new TtsVoiceInfo { Id = id, Name = id });
                    }
                    else if (token is JObject obj)
                    {
                        string id = (obj["id"] ?? obj["voice_id"] ?? obj["name"])?.ToString()?.Trim() ?? "";
                        string name = (obj["name"] ?? obj["id"])?.ToString()?.Trim() ?? id;
                        string gender = obj["gender"]?.ToString()?.Trim() ?? "";
                        string lang = (obj["language"] ?? obj["lang"])?.ToString()?.Trim() ?? "";
                        if (id.Length > 0)
                        {
                            list.Add(new TtsVoiceInfo { Id = id, Name = name, Gender = gender, Language = lang });
                        }
                    }
                }
            }
            catch (JsonException)
            {
            }
            return list;
        }

        /// <summary>Decodifica un buffer WAV (PCM 8/16/24/32 bits o IEEE float 32 bits) en muestras normalizadas [-1, 1].</summary>
        public static bool TryDecodeWav(byte[] wavBytes, out float[] samples, out int channels, out int sampleRate)
        {
            samples = null;
            channels = 0;
            sampleRate = 0;
            if (wavBytes == null || wavBytes.Length < 44) return false;
            if (wavBytes[0] != 'R' || wavBytes[1] != 'I' || wavBytes[2] != 'F' || wavBytes[3] != 'F'
                || wavBytes[8] != 'W' || wavBytes[9] != 'A' || wavBytes[10] != 'V' || wavBytes[11] != 'E')
            {
                return false;
            }

            int audioFormat = 0;
            int bitsPerSample = 0;
            int dataOffset = -1;
            int dataSize = 0;

            long offset = 12;
            while (offset + 8 <= wavBytes.Length)
            {
                int off = (int)offset;
                string chunkId = Encoding.ASCII.GetString(wavBytes, off, 4);
                uint chunkSize = ReadUInt32LE(wavBytes, off + 4);
                long payloadStart = offset + 8;

                if (chunkId == "fmt " && chunkSize >= 16 && payloadStart + 16 <= wavBytes.Length)
                {
                    int p = (int)payloadStart;
                    audioFormat = ReadUInt16LE(wavBytes, p);
                    channels = ReadUInt16LE(wavBytes, p + 2);
                    sampleRate = (int)ReadUInt32LE(wavBytes, p + 4);
                    bitsPerSample = ReadUInt16LE(wavBytes, p + 14);
                    if (audioFormat == 0xFFFE && chunkSize >= 40 && payloadStart + 26 <= wavBytes.Length)
                    {
                        audioFormat = ReadUInt16LE(wavBytes, p + 24);
                    }
                }
                else if (chunkId == "data")
                {
                    dataOffset = (int)payloadStart;
                    long remaining = wavBytes.Length - payloadStart;
                    if (chunkSize == 0 || chunkSize == 0xFFFFFFFF || chunkSize > remaining)
                    {
                        dataSize = (int)remaining;
                    }
                    else
                    {
                        dataSize = (int)chunkSize;
                    }
                    break;
                }

                long advance = 8L + chunkSize + (chunkSize & 1L);
                if (advance <= 8 && chunkSize == 0xFFFFFFFF) break;
                offset += advance;
            }

            if (dataOffset < 0 || dataSize <= 0 || channels <= 0 || sampleRate <= 0) return false;

            int bytesPerSample = bitsPerSample / 8;
            if (bytesPerSample <= 0) return false;
            int sampleCount = dataSize / bytesPerSample;
            if (sampleCount <= 0) return false;

            if (audioFormat == 1 && (bitsPerSample == 8 || bitsPerSample == 16 || bitsPerSample == 24 || bitsPerSample == 32))
            {
                samples = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    int p = dataOffset + i * bytesPerSample;
                    if (bitsPerSample == 8)
                    {
                        samples[i] = (wavBytes[p] - 128) / 128f;
                    }
                    else if (bitsPerSample == 16)
                    {
                        short v = (short)(wavBytes[p] | (wavBytes[p + 1] << 8));
                        samples[i] = v / 32768f;
                    }
                    else if (bitsPerSample == 24)
                    {
                        int v = wavBytes[p] | (wavBytes[p + 1] << 8) | (wavBytes[p + 2] << 16);
                        if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                        samples[i] = v / 8388608f;
                    }
                    else
                    {
                        int v = (int)ReadUInt32LE(wavBytes, p);
                        samples[i] = (float)(v / 2147483648.0);
                    }
                }
                return true;
            }

            if (audioFormat == 3 && bitsPerSample == 32)
            {
                samples = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    int p = dataOffset + i * 4;
                    float f = ReadFloatLE(wavBytes, p);
                    if (float.IsNaN(f) || float.IsInfinity(f)) f = 0f;
                    else if (f > 1f) f = 1f;
                    else if (f < -1f) f = -1f;
                    samples[i] = f;
                }
                return true;
            }

            return false;
        }

        private static ushort ReadUInt16LE(byte[] b, int offset)
        {
            return (ushort)(b[offset] | (b[offset + 1] << 8));
        }

        private static uint ReadUInt32LE(byte[] b, int offset)
        {
            return (uint)(b[offset] | (b[offset + 1] << 8) | (b[offset + 2] << 16) | (b[offset + 3] << 24));
        }

        private static float ReadFloatLE(byte[] b, int offset)
        {
            if (BitConverter.IsLittleEndian) return BitConverter.ToSingle(b, offset);
            byte[] tmp = { b[offset + 3], b[offset + 2], b[offset + 1], b[offset] };
            return BitConverter.ToSingle(tmp, 0);
        }

        public static string DescribeError(TtsProvider provider, long status, string networkError, string body)
        {
            string name = ProviderDisplayName(provider);
            if (status == 0) return ModLang.Pick(
                "No se pudo conectar con el servicio de voz TTS (" + name + "). Comprueba que esté abierto o la dirección.",
                "Could not connect to the TTS voice service (" + name + "). Check that it is running or the URL.",
                "Не удалось подключиться к сервису озвучки TTS (" + name + "). Проверь, запущен ли он или адрес.");
            bool noCredits = status == 402 || (body != null && body.IndexOf("insufficient_credits", StringComparison.OrdinalIgnoreCase) >= 0);
            if (noCredits) return ModLang.Pick(
                "Tu cuenta de voz TTS (" + name + ") no tiene saldo suficiente.",
                "Your TTS voice account (" + name + ") does not have enough balance.",
                "На твоём аккаунте озвучки TTS (" + name + ") недостаточно средств.");
            if (status == 401 || status == 403) return ModLang.Pick(
                "El servicio de voz TTS (" + name + ") rechazó la clave o sesión.",
                "The TTS voice service (" + name + ") rejected the API key or session.",
                "Сервис озвучки TTS (" + name + ") отклонил API-ключ или сессию.");
            if (status == 404) return ModLang.Pick(
                "El servicio de voz TTS (" + name + ") no encontró la ruta o la voz indicada.",
                "The TTS voice service (" + name + ") could not find the endpoint or requested voice.",
                "Сервис озвучки TTS (" + name + ") не нашёл адрес или указанный голос.");
            if (status == 429) return ModLang.Pick(
                "Demasiadas peticiones de voz TTS (" + name + "). Espera un momento.",
                "Too many TTS voice requests (" + name + "). Wait a moment.",
                "Слишком много запросов к озвучке TTS (" + name + "). Подожди немного.");
            if (status >= 500) return ModLang.Pick(
                "El servicio de voz TTS (" + name + ") ha fallado. Inténtalo de nuevo.",
                "The TTS voice service (" + name + ") failed. Please try again.",
                "Сбой в работе сервиса озвучки TTS (" + name + "). Попробуй ещё раз.");
            return ModLang.Pick(
                "El servicio de voz TTS (" + name + ") rechazó la petición (HTTP " + status + ").",
                "The TTS voice service (" + name + ") rejected the request (HTTP " + status + ").",
                "Сервис озвучки TTS (" + name + ") отклонил запрос (HTTP " + status + ").");
        }
    }
}

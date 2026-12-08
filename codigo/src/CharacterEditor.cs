using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OfflineCompanionsAI
{
    /// <summary>Ventana dentro del juego para editar la ficha de un compañero.</summary>
    public sealed class CharacterEditor : MonoBehaviour
    {
        private const float DesignHeight = 1080f;

        public static bool IsOpen { get; private set; }

        /// <summary>Callback opcional para cambiar el idioma del mod desde el editor y guardarlo en la configuración.</summary>
        public static Action<ModLanguage> OnLanguageChanged;

        public static Func<bool> GetTtsEnabled;
        public static Action<bool> SetTtsEnabled;
        public static Func<TtsProvider> GetTtsProvider;
        public static Action<TtsProvider> SetTtsProvider;
        public static Action<Component, string, string> OnTestVoice;
        public static Func<IList<TtsVoiceInfo>> GetAvailableVoices;
        public static Func<Component, string, CharacterProfile, string> OnExportCharacter;
        public static Func<List<KeyValuePair<string, string>>> ListExportedCharacters;
        public static Func<string, CharacterExport> OnLoadExportedCharacter;
        public static Func<Component, string, bool> OnApplyAppearance;

        /// <summary>Evita que la misma pulsación de Esc que cierra el editor abra el menú del juego.</summary>
        internal static int BlockMenuUntilFrame { get; private set; }

        private static Component _editing;
        private static float _healthAtOpen;

        private string _companionName;
        private CharacterProfile _original;
        private CharacterProfile _edit;
        public delegate void SaveHandler(CharacterProfile profile, bool profileChanged, MemoryTexts memories, bool memoriesChanged, bool forgetAll);

        private MemoryTexts _originalMemories;
        private MemoryTexts _memories;
        private string _emptyHint;
        private Func<string> _emptyHintProvider;
        private bool _forget;
        private SaveHandler _onSave;
        private bool _showImportList;
        private bool _importAppearance = true;
        private string _pendingAppearance;
        private string _transferNotice;
        private List<KeyValuePair<string, string>> _exportFiles;
        private Rect _window;
        private Vector2 _scroll;
        private GUIStyle _label;
        private GUIStyle _area;
        private GUIStyle _field;
        private GUIStyle _button;

        /// <summary>El compañero espera mientras se edita, salvo que esté en peligro.</summary>
        internal static bool ShouldHold(Component companion)
        {
            if (!IsOpen || _editing == null || companion == null || companion.gameObject != _editing.gameObject) return false;
            Character character = _editing.GetComponent<Character>();
            return character != null && !character.IsSwimming() && character.GetHealth() >= _healthAtOpen;
        }

        public void Open(Component companion, string companionName, CharacterProfile profile, MemoryTexts memories, string emptyHint, SaveHandler onSave, Func<string> emptyHintProvider = null)
        {
            _editing = companion;
            _companionName = companionName;
            _healthAtOpen = companion.GetComponent<Character>()?.GetHealth() ?? 0f;
            _original = profile;
            _edit = profile.Clone();
            _originalMemories = memories;
            _memories = new MemoryTexts { Facts = memories.Facts, Events = memories.Events, Summary = memories.Summary };
            _emptyHint = emptyHint;
            _emptyHintProvider = emptyHintProvider;
            _forget = false;
            _onSave = onSave;
            _showImportList = false;
            _importAppearance = true;
            _pendingAppearance = null;
            _transferNotice = null;
            _exportFiles = null;
            _scroll = Vector2.zero;
            _window = default;
            IsOpen = true;
        }

        private void Close()
        {
            IsOpen = false;
            BlockMenuUntilFrame = Time.frameCount + 1;
            _onSave = null;
            _editing = null;
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            KeepCursorFree();
        }

        private void LateUpdate()
        {
            if (IsOpen) KeepCursorFree();
        }

        private static void KeepCursorFree()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            if (Player.m_localPlayer == null)
            {
                Close();
                return;
            }

            EnsureStyles();
            float scale = Mathf.Max(0.5f, Screen.height / DesignHeight);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            if (_window.width <= 0f)
            {
                float w = Mathf.Min(980f, width - 40f);
                float h = Mathf.Min(900f, height - 40f);
                _window = new Rect((width - w) / 2f, (height - h) / 2f, w, h);
            }
            string title = ModLang.Pick("Personaje de " + _companionName, _companionName + "'s Character", "Персонаж: " + _companionName);
            _window = GUI.ModalWindow(GetInstanceID(), _window, DrawWindow, title);
        }

        private void EnsureStyles()
        {
            if (_label != null) return;
            _label = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = true };
            _area = new GUIStyle(GUI.skin.textArea) { fontSize = 18, wordWrap = true };
            _field = new GUIStyle(GUI.skin.textField) { fontSize = 18 };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 20 };
        }

        private void DrawWindow(int id)
        {
            _scroll = GUILayout.BeginScrollView(_scroll);
            DrawLanguageSelector();
            DrawTtsSelector();
            DrawImportExport();
            string emptyHint = _emptyHintProvider != null ? _emptyHintProvider() : _emptyHint;
            _edit.Instructions = Field(
                ModLang.Pick("Instrucciones", "Instructions", "Инструкции"),
                ModLang.Pick("Quién es y cómo se comporta. ", "Who they are and how they behave. ", "Кто он и как себя ведёт. ") + emptyHint,
                _edit.Instructions,
                170f);
            DrawPresets();
            DrawInclination();
            DrawCombatRole();
            DrawVoiceField();
            _edit.Lore = Field(
                ModLang.Pick("Historia", "Backstory", "Предыстория"),
                ModLang.Pick("Su pasado, su familia, sus motivos...", "Their past, family, motives...", "Прошлое, семья, мотивы..."),
                _edit.Lore,
                200f);
            _edit.Rules = Field(
                ModLang.Pick("Reglas", "Rules", "Правила"),
                ModLang.Pick("Lo que siempre debe cumplir. Ejemplo: \"Llámame capitán\".", "What they must always follow. Example: \"Call me captain\".", "Чему всегда следовать. Пример: «Зови меня капитаном»."),
                _edit.Rules,
                130f);
            _memories.Facts = Field(
                ModLang.Pick("Hechos firmes", "Core Facts", "Твёрдые факты"),
                ModLang.Pick("Lo que nunca debe olvidar, uno por línea. Los resúmenes no los tocan.", "What they must never forget, one per line. Summaries do not alter these.", "То, что нельзя забывать, по одному на строку. Сводки их не меняют."),
                _memories.Facts,
                110f);
            _memories.Events = Field(
                ModLang.Pick("Vivencias", "Experiences", "События"),
                ModLang.Pick("Lo que ha ocurrido de verdad en la partida, uno por línea. Se anota solo.", "What actually happened in the game, one per line. Recorded automatically.", "Что происходило в игре, по одному на строку. Записывается само."),
                _memories.Events,
                110f);
            _memories.Summary = Field(
                ModLang.Pick("Otros recuerdos", "Other Memories", "Прочие воспоминания"),
                ModLang.Pick("El resumen de lo que han hablado. Se reescribe solo, pero puedes corregirlo.", "Summary of your conversations. Rewritten automatically, but you can edit it.", "Краткая сводка разговоров. Обновляется сама, но её можно править."),
                _memories.Summary,
                130f);
            _forget = GUILayout.Toggle(_forget, ModLang.Pick(
                " Al guardar, borrar todos sus recuerdos y conversaciones",
                " When saving, erase all memories and conversations",
                " При сохранении стереть все воспоминания и разговоры"));
            GUILayout.Space(10f);
            GUILayout.EndScrollView();

            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModLang.Pick(
                "Si cambias la ficha, olvida la conversación reciente. Esc cancela.",
                "If you change the character sheet, recent conversation is forgotten. Esc cancels.",
                "При изменении анкеты недавний разговор забывается. Esc — отмена."), GUI.skin.label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModLang.Pick("Cancelar", "Cancel", "Отмена"), _button, GUILayout.Width(150f), GUILayout.Height(44f)))
            {
                Close();
                return;
            }
            if (GUILayout.Button(ModLang.Pick("Guardar", "Save", "Сохранить"), _button, GUILayout.Width(150f), GUILayout.Height(44f)))
            {
                SaveHandler save = _onSave;
                Component target = _editing;
                CharacterProfile result = _edit;
                MemoryTexts memories = _memories;
                string pendingAppearance = _pendingAppearance;
                bool forget = _forget;
                bool profileChanged = !result.SameContentAs(_original);
                bool memoriesChanged = !memories.SameAs(_originalMemories);
                Close();
                if (!string.IsNullOrWhiteSpace(pendingAppearance)) OnApplyAppearance?.Invoke(target, pendingAppearance);
                if (profileChanged || memoriesChanged || forget) save(result, profileChanged, memories, memoriesChanged, forget);
                return;
            }
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        private void DrawLanguageSelector()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModLang.Pick("Idioma del mod:", "Mod Language:", "Язык мода:"), _label, GUILayout.Width(170f));
            ModLanguage current = ModLang.Current;
            if (GUILayout.Toggle(current == ModLanguage.English, "English", _button, GUILayout.Width(110f)) && current != ModLanguage.English)
            {
                SetLanguage(ModLanguage.English);
            }
            if (GUILayout.Toggle(current == ModLanguage.Spanish, "Español", _button, GUILayout.Width(110f)) && current != ModLanguage.Spanish)
            {
                SetLanguage(ModLanguage.Spanish);
            }
            if (GUILayout.Toggle(current == ModLanguage.Russian, "Русский", _button, GUILayout.Width(110f)) && current != ModLanguage.Russian)
            {
                SetLanguage(ModLanguage.Russian);
            }
            if (GUILayout.Toggle(current == ModLanguage.Auto, ModLang.Pick("Automático", "Auto (Game)", "Авто (игра)"), _button, GUILayout.Width(130f)) && current != ModLanguage.Auto)
            {
                SetLanguage(ModLanguage.Auto);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
        }

        private static void SetLanguage(ModLanguage lang)
        {
            ModLang.Current = lang;
            Companions.ModLocalization.Refresh();
            OnLanguageChanged?.Invoke(lang);
        }

        private void DrawTtsSelector()
        {
            if (GetTtsEnabled == null || GetTtsProvider == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModLang.Pick("Voz TTS:", "TTS Voice:", "Озвучка TTS:"), _label, GUILayout.Width(170f));
            bool enabled = GetTtsEnabled();
            string toggleLabel = enabled
                ? ModLang.Pick("Activada", "On", "Вкл")
                : ModLang.Pick("Desactivada", "Off", "Выкл");
            bool nextEnabled = GUILayout.Toggle(enabled, toggleLabel, _button, GUILayout.Width(120f));
            if (nextEnabled != enabled) SetTtsEnabled?.Invoke(nextEnabled);

            TtsProvider current = GetTtsProvider();
            DrawTtsProviderButton(current, TtsProvider.Player2, "Player2", 100f);
            DrawTtsProviderButton(current, TtsProvider.OpenAI, "OpenAI", 100f);
            DrawTtsProviderButton(current, TtsProvider.ElevenLabs, "ElevenLabs", 120f);
            DrawTtsProviderButton(current, TtsProvider.Local, ModLang.Pick("Local", "Local", "Локал."), 100f);
            DrawTtsProviderButton(current, TtsProvider.Windows, "Windows", 110f);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
        }

        private void DrawTtsProviderButton(TtsProvider current, TtsProvider target, string label, float width)
        {
            if (GUILayout.Toggle(current == target, label, _button, GUILayout.Width(width)) && current != target)
            {
                SetTtsProvider?.Invoke(target);
            }
        }

        private void DrawVoiceField()
        {
            GUILayout.Label(ModLang.Pick("Voz del personaje (TTS)", "Character Voice (TTS)", "Голос персонажа (TTS)"), _label);
            GUILayout.Label(ModLang.Pick(
                "ID o nombre de voz para este compañero. Vacío: usa la voz global o elige una automáticamente.",
                "Voice ID or name for this companion. Leave empty to use the global setting or automatic selection.",
                "ID или имя голоса для этого спутника. Если пусто — используется общий голос или автовыбор."));
            GUILayout.BeginHorizontal();
            _edit.Voice = GUILayout.TextField(_edit.Voice ?? "", 160, _field, GUILayout.Height(36f), GUILayout.ExpandWidth(true));
            IList<TtsVoiceInfo> catalog = GetAvailableVoices?.Invoke();
            if (catalog != null && catalog.Count > 0)
            {
                if (GUILayout.Button(ModLang.Pick("Cambiar voz", "Next Voice", "Сменить голос"), _button, GUILayout.Width(155f), GUILayout.Height(36f)))
                {
                    CycleCatalogVoice(catalog);
                }
            }
            if (GUILayout.Button(ModLang.Pick("Probar voz", "Test Voice", "Проверить"), _button, GUILayout.Width(145f), GUILayout.Height(36f)))
            {
                OnTestVoice?.Invoke(_editing, _companionName, _edit.Voice);
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(10f);
        }

        private void CycleCatalogVoice(IList<TtsVoiceInfo> catalog)
        {
            string current = (_edit.Voice ?? "").Trim();
            int index = -1;
            for (int i = 0; i < catalog.Count; i++)
            {
                TtsVoiceInfo v = catalog[i];
                if (string.Equals(v.Id, current, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(v.Name, current, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
            int next = (index + 1) % catalog.Count;
            _edit.Voice = catalog[next].Id;
        }

        /// <summary>Solo con las instrucciones vacías: un clic de más no debe borrar una ficha escrita a mano.</summary>
        private void DrawPresets()
        {
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && string.IsNullOrWhiteSpace(_edit.Instructions);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModLang.Pick("Perfiles:", "Presets:", "Шаблоны:"), _label, GUILayout.Width(100f));
            foreach (PersonalityPreset preset in PersonalityPresets.All)
            {
                if (GUILayout.Button(preset.Name, _button)) _edit.Instructions = preset.Text;
            }
            GUILayout.EndHorizontal();
            GUI.enabled = wasEnabled;
            GUILayout.Space(10f);
        }

        private void DrawInclination()
        {
            GUILayout.Label(ModLang.Pick("Inclinación", "Inclination", "Склонность"), _label);
            GUILayout.Label(ModLang.Pick(
                "A qué tiende por su cuenta: nunca pasa por encima de tus órdenes. Automática usa la de su perfil; una ficha escrita a mano no tiene.",
                "What they gravitate toward on their own: never overrides your orders. Automatic uses their preset's inclination; a custom-written sheet has none.",
                "К чему стремится сам: никогда не отменяет твоих приказов. «Авто» берёт из шаблона; у созданной вручную анкеты её нет."));
            GUILayout.BeginHorizontal();
            string current = (_edit.Inclination ?? "").Trim();
            foreach (KeyValuePair<string, string> choice in Inclinations.Choices)
            {
                if (GUILayout.Toggle(current == choice.Key, choice.Value, _button)) _edit.Inclination = choice.Key;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(10f);
        }

        private void DrawCombatRole()
        {
            GUILayout.Label(ModLang.Pick("Rol de combate", "Combat Role", "Боевая роль"), _label);
            GUILayout.Label(ModLang.Pick(
                "Tanque: prioriza y atrae enemigos pesados para proteger al grupo. Distancia: mantiene arco/ballesta lejos del peligro. Magia: usa bastones de Eitr desde la retaguardia.",
                "Tank: prioritizes and taunts heavy enemies to protect the party. Ranged: keeps bow/crossbow at safe range. Magic: casts Eitr staves from the backline.",
                "Танк: отвлекает тяжёлых врагов и защищает отряд. Стрелок: держит дистанцию с луком/арбалетом. Маг: использует посохи эйтра из тыла."));
            GUILayout.BeginHorizontal();
            string current = CombatRoles.Normalize(_edit.CombatRole);
            string[] roles = { CombatRoles.Auto, CombatRoles.Tank, CombatRoles.Ranged, CombatRoles.Magic };
            for (int i = 0; i < roles.Length; i++)
            {
                string key = roles[i];
                if (GUILayout.Toggle(current == key, CombatRoles.Label(key), _button)) _edit.CombatRole = key;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(10f);
        }

        private void DrawImportExport()
        {
            if (OnExportCharacter == null && ListExportedCharacters == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModLang.Pick("Ficha JSON:", "JSON Card:", "Карточка JSON:"), _label, GUILayout.Width(170f));
            if (OnExportCharacter != null && GUILayout.Button(ModLang.Pick("Exportar JSON", "Export JSON", "Экспорт JSON"), _button, GUILayout.Width(165f), GUILayout.Height(34f)))
            {
                _transferNotice = OnExportCharacter(_editing, _companionName, _edit);
                if (_showImportList && ListExportedCharacters != null) _exportFiles = ListExportedCharacters();
            }
            if (ListExportedCharacters != null && GUILayout.Button(
                _showImportList
                    ? ModLang.Pick("Cerrar lista", "Hide list", "Скрыть список")
                    : ModLang.Pick("Importar JSON", "Import JSON", "Импорт JSON"),
                _button, GUILayout.Width(165f), GUILayout.Height(34f)))
            {
                _showImportList = !_showImportList;
                if (_showImportList) _exportFiles = ListExportedCharacters();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_transferNotice))
            {
                GUILayout.Label(_transferNotice);
            }

            if (_showImportList)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                _importAppearance = GUILayout.Toggle(_importAppearance, ModLang.Pick(
                    " Aplicar también la apariencia (cabello, piel, género) al guardar",
                    " Also apply appearance (hair, skin, model) when saving",
                    " Также применить внешность (волосы, кожу, модель) при сохранении"));
                if (_exportFiles == null || _exportFiles.Count == 0)
                {
                    GUILayout.Label(ModLang.Pick(
                        "No hay fichas exportadas todavía. Pulsa «Exportar JSON» o coloca archivos .json en la carpeta exportados.",
                        "No exported character cards yet. Click \"Export JSON\" or place .json files in the exportados folder.",
                        "Экспортированных карточек пока нет. Нажми «Экспорт JSON» или помести .json-файлы в папку exportados."));
                }
                else
                {
                    for (int i = 0; i < _exportFiles.Count; i++)
                    {
                        KeyValuePair<string, string> entry = _exportFiles[i];
                        if (GUILayout.Button(ModLang.Pick("Cargar: ", "Load: ", "Загрузить: ") + entry.Key, _button, GUILayout.Height(32f)))
                        {
                            CharacterExport loaded = OnLoadExportedCharacter?.Invoke(entry.Value);
                            if (loaded == null)
                            {
                                _transferNotice = ModLang.Pick("No se pudo leer el archivo JSON.", "Could not read the JSON file.", "Не удалось прочитать файл JSON.");
                            }
                            else
                            {
                                CharacterProfile imported = loaded.ToProfile();
                                _edit.Instructions = imported.Instructions;
                                _edit.Lore = imported.Lore;
                                _edit.Rules = imported.Rules;
                                _edit.Inclination = imported.Inclination;
                                _edit.CombatRole = imported.CombatRole;
                                _edit.Voice = imported.Voice;
                                _pendingAppearance = _importAppearance ? loaded.Appearance : null;
                                _showImportList = false;
                                _transferNotice = ModLang.Pick(
                                    "Ficha cargada desde " + entry.Key + ". Pulsa Guardar para aplicarla.",
                                    "Card loaded from " + entry.Key + ". Click Save to apply it.",
                                    "Карточка загружена из " + entry.Key + ". Нажми «Сохранить», чтобы применить.");
                            }
                        }
                    }
                }
                GUILayout.EndVertical();
            }
            GUILayout.Space(8f);
        }

        private string Field(string title, string hint, string value, float height)
        {
            GUILayout.Label(title, _label);
            GUILayout.Label(hint + "  (" + (value ?? "").Length + "/" + CharacterProfile.MaxFieldLength + ")");
            string result = GUILayout.TextArea(value ?? "", CharacterProfile.MaxFieldLength, _area, GUILayout.Height(height));
            GUILayout.Space(10f);
            return result;
        }
    }

    /// <summary>Cubre al resto de sistemas: mientras se escribe, ningún botón del juego se activa.</summary>
    [HarmonyPatch]
    internal static class EditorButtonPatches
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.Method(typeof(ZInput), nameof(ZInput.GetButton), new[] { typeof(string) });
            yield return AccessTools.Method(typeof(ZInput), nameof(ZInput.GetButtonDown), new[] { typeof(string) });
            yield return AccessTools.Method(typeof(ZInput), nameof(ZInput.GetButtonUp), new[] { typeof(string) });
            yield return AccessTools.Method(typeof(ZInput), nameof(ZInput.GetKey), new[] { typeof(KeyCode), typeof(bool) });
            yield return AccessTools.Method(typeof(ZInput), nameof(ZInput.GetKeyDown), new[] { typeof(KeyCode), typeof(bool) });
        }

        [HarmonyPostfix]
        private static void Postfix(ref bool __result)
        {
            if (CharacterEditor.IsOpen || PartyOverviewPanel.IsOpen) __result = false;
        }
    }

    /// <summary>Mientras el editor está abierto, el teclado escribe en él y no mueve al personaje.</summary>
    [HarmonyPatch]
    internal static class EditorInputPatches
    {
        [HarmonyPatch(typeof(Player), "TakeInput")]
        [HarmonyPostfix]
        private static void PlayerTakeInput(ref bool __result)
        {
            if (CharacterEditor.IsOpen || PartyOverviewPanel.IsOpen) __result = false;
        }

        [HarmonyPatch(typeof(PlayerController), "TakeInput")]
        [HarmonyPostfix]
        private static void ControllerTakeInput(ref bool __result)
        {
            if (CharacterEditor.IsOpen || PartyOverviewPanel.IsOpen) __result = false;
        }

        // El movimiento, el mapa, el menú, el chat y el cursor consultan esto antes de leer el teclado.
        [HarmonyPatch(typeof(TextInput), nameof(TextInput.IsVisible))]
        [HarmonyPostfix]
        private static void TextInputVisible(ref bool __result)
        {
            if (CharacterEditor.IsOpen || PartyOverviewPanel.IsOpen) __result = true;
        }

        /// <summary>Hace que el compañero espere con el mismo mecanismo que usa la rueda de órdenes.</summary>
        internal static void HoldCompanionPostfix(Component __0, ref bool __result)
        {
            if (CharacterEditor.ShouldHold(__0) || (ExtraHold != null && ExtraHold(__0))) __result = true;
        }

        /// <summary>Otras tareas del mod que necesitan pausar la IA del compañero, como golpear una planta.</summary>
        internal static Func<Component, bool> ExtraHold;

        [HarmonyPatch(typeof(Hud), "InRadial")]
        [HarmonyPostfix]
        private static void InRadial(ref bool __result)
        {
            if (CharacterEditor.IsOpen || PartyOverviewPanel.IsOpen) __result = true;
        }

        [HarmonyPatch(typeof(Menu), "Show")]
        [HarmonyPrefix]
        private static bool MenuShow()
        {
            return !CharacterEditor.IsOpen
                && !PartyOverviewPanel.IsOpen
                && Time.frameCount > CharacterEditor.BlockMenuUntilFrame
                && Time.frameCount > PartyOverviewPanel.BlockMenuUntilFrame;
        }
    }
}

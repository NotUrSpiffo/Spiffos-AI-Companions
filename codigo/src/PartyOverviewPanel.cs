using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfflineCompanionsAI
{
    public sealed class PartyMemberInfo
    {
        public Component Companion;
        public string Id;
        public string Name;
        public string Status;
        public string Location;
        public bool Loaded;
        public bool Dead;
        public float Health;
        public float MaxHealth;
        public int Stance;
        public int Role;
        public int PreparedFoodCount;
        public int ActiveFoodSlots;
        public int MaxFoodSlots;
    }

    /// <summary>Panel rápido de estado del grupo (tecla configurable o /equipo /party).</summary>
    public sealed class PartyOverviewPanel : MonoBehaviour
    {
        private const float DesignHeight = 1080f;

        public static bool IsOpen { get; private set; }
        internal static int BlockMenuUntilFrame { get; private set; }

        public static Func<List<PartyMemberInfo>> GetMembers;
        public static Action<Component> OnEditCompanion;
        public static Action<Component, int> OnChangeStance;
        public static Action<Component, int> OnChangeRole;

        private Rect _window;
        private Vector2 _scroll;
        private GUIStyle _header;
        private GUIStyle _nameStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _button;
        private List<PartyMemberInfo> _cached = new List<PartyMemberInfo>();
        private float _nextRefresh;

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (CharacterEditor.IsOpen) return;
            _window = default;
            _scroll = Vector2.zero;
            _nextRefresh = 0f;
            RefreshNow();
            IsOpen = true;
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            BlockMenuUntilFrame = Time.frameCount + 1;
        }

        private void RefreshNow()
        {
            _cached = GetMembers != null ? GetMembers() : new List<PartyMemberInfo>();
            _nextRefresh = Time.time + 0.5f;
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (Player.m_localPlayer == null || CharacterEditor.IsOpen)
            {
                Close();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            if (Time.time >= _nextRefresh) RefreshNow();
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

        private void EnsureStyles()
        {
            if (_header != null) return;
            _header = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = true };
            _nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 21, fontStyle = FontStyle.Bold };
            _bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 17 };
        }

        private void OnGUI()
        {
            if (!IsOpen || Player.m_localPlayer == null) return;
            EnsureStyles();

            float scale = Mathf.Max(0.5f, Screen.height / DesignHeight);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            if (_window.width <= 0f)
            {
                float w = Mathf.Min(860f, width - 40f);
                float h = Mathf.Min(720f, height - 60f);
                _window = new Rect((width - w) / 2f, (height - h) / 2f, w, h);
            }

            string title = ModLang.Pick(
                "Estado del grupo (" + _cached.Count + ")",
                "Party Status (" + _cached.Count + ")",
                "Состояние отряда (" + _cached.Count + ")");
            _window = GUI.ModalWindow(GetInstanceID(), _window, DrawWindow, title);
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModLang.Pick(
                "Vista rápida de tus compañeros. Esc para cerrar.",
                "Quick overview of your companions. Press Esc to close.",
                "Быстрый обзор ваших спутников. Нажмите Esc для закрытия."), _bodyStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ModLang.Pick("Actualizar", "Refresh", "Обновить"), _button, GUILayout.Width(120f), GUILayout.Height(32f)))
            {
                RefreshNow();
            }
            if (GUILayout.Button(ModLang.Pick("Cerrar", "Close", "Закрыть"), _button, GUILayout.Width(100f), GUILayout.Height(32f)))
            {
                Close();
                return;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);

            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_cached.Count == 0)
            {
                GUILayout.Label(ModLang.Pick(
                    "No hay compañeros registrados en este mundo.",
                    "No companions registered in this world.",
                    "В этом мире нет зарегистрированных спутников."), _header);
            }
            else
            {
                for (int i = 0; i < _cached.Count; i++)
                {
                    DrawCard(_cached[i]);
                }
            }
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        private void DrawCard(PartyMemberInfo m)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label(m.Name, _nameStyle);
            GUILayout.FlexibleSpace();
            string hpText;
            if (m.Dead) hpText = ModLang.Pick("Muerto", "Dead", "Погиб");
            else if (!m.Loaded) hpText = ModLang.Pick("Fuera de zona", "Away", "Вдалеке");
            else hpText = Mathf.RoundToInt(m.Health) + " / " + Mathf.RoundToInt(m.MaxHealth) + " HP";
            GUILayout.Label(hpText + (string.IsNullOrEmpty(m.Location) ? "" : "  •  " + m.Location), _header);
            GUILayout.EndHorizontal();

            string stanceText = CompanionActions.StanceName(m.Stance);
            string roleText = CombatRoles.Label(CombatRoles.FromCode(m.Role));
            string foodText = m.Loaded && !m.Dead
                ? ModLang.Pick(
                    m.PreparedFoodCount + " platos preparados (" + m.ActiveFoodSlots + "/" + m.MaxFoodSlots + " activos)",
                    m.PreparedFoodCount + " prepared dishes (" + m.ActiveFoodSlots + "/" + m.MaxFoodSlots + " active)",
                    m.PreparedFoodCount + " готовых блюд (" + m.ActiveFoodSlots + "/" + m.MaxFoodSlots + " актив.)")
                : "—";

            GUILayout.Label(
                ModLang.Pick("Actividad: ", "Activity: ", "Занятие: ") + (string.IsNullOrEmpty(m.Status) ? "—" : m.Status),
                _bodyStyle);
            GUILayout.Label(
                ModLang.Pick("Postura: ", "Stance: ", "Стойка: ") + stanceText
                + "   |   " + ModLang.Pick("Rol: ", "Role: ", "Роль: ") + roleText
                + "   |   " + ModLang.Pick("Comida: ", "Food: ", "Еда: ") + foodText,
                _bodyStyle);

            if (m.Loaded && !m.Dead && m.Companion != null)
            {
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(ModLang.Pick("Cambiar postura", "Cycle Stance", "Сменить стойку"), _button, GUILayout.Height(30f)))
                {
                    int nextStance = (m.Stance + 1) % 4;
                    OnChangeStance?.Invoke(m.Companion, nextStance);
                    RefreshNow();
                }
                if (GUILayout.Button(ModLang.Pick("Cambiar rol", "Cycle Role", "Сменить роль"), _button, GUILayout.Height(30f)))
                {
                    int nextRole = (m.Role + 1) % 4;
                    OnChangeRole?.Invoke(m.Companion, nextRole);
                    RefreshNow();
                }
                if (GUILayout.Button(ModLang.Pick("Editar ficha", "Edit Character", "Анкета"), _button, GUILayout.Height(30f)))
                {
                    Component target = m.Companion;
                    Close();
                    OnEditCompanion?.Invoke(target);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUILayout.Space(6f);
        }
    }
}

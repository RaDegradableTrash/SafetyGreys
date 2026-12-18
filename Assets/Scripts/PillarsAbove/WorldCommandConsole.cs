using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PillarGridGenerator))]
    public sealed class WorldCommandConsole : MonoBehaviour
    {
        private static WorldCommandConsole active;
        public static bool IsOpen => active != null && active.isOpen;
        public string LastResponse => messages.Count == 0 ? "" : messages[messages.Count - 1];
        private PillarGridGenerator world;
        private bool isOpen;
        private int pendingFocusFrames;
        private string input = "";
        private readonly List<string> messages = new List<string>();
        private float visibleUntil;

        private void Awake() { world = GetComponent<PillarGridGenerator>(); }
        private void OnDisable() { if (active == this) active = null; isOpen = false; }

        public void Open(bool slash = true)
        {
            active = this;
            isOpen = true;
            pendingFocusFrames = 3;
            input = slash ? "/" : "";
        }

        public string ExecuteCommand(string command)
        {
            if (world == null) world = GetComponent<PillarGridGenerator>();
            var words = (command ?? "").Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 1 && string.Equals(words[0], "/seed", StringComparison.OrdinalIgnoreCase))
                return "Seed: " + world.IslandSeed.ToString(CultureInfo.InvariantCulture);
            if (words.Length == 3 && string.Equals(words[0], "/seed", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(words[1], "refresh", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(words[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
            {
                world.RegenerateIsland(seed, world.IslandSettings);
                return "World regenerated. Seed: " + seed.ToString(CultureInfo.InvariantCulture);
            }
            return "Usage: /seed  or  /seed refresh <32-bit integer>";
        }

        public void SubmitCommand(string command)
        {
            try { messages.Add(ExecuteCommand(command)); }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                messages.Add("World command failed. See Console for details.");
            }
            if (messages.Count > 6) messages.RemoveAt(0);
            visibleUntil = Time.unscaledTime + 12f;
            isOpen = false;
            if (active == this) active = null;
        }

        private void OnGUI()
        {
            var current = Event.current;
            if (current.type == EventType.KeyDown)
            {
                if (!isOpen && (current.keyCode == KeyCode.Slash || current.keyCode == KeyCode.Return || current.keyCode == KeyCode.T))
                {
                    Open(current.keyCode == KeyCode.Slash);
                    current.Use();
                }
                else if (isOpen && current.keyCode == KeyCode.Escape)
                {
                    isOpen = false; active = null; current.Use();
                }
                else if (isOpen && (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter))
                {
                    SubmitCommand(input); current.Use();
                }
            }
            if (!isOpen && Time.unscaledTime > visibleUntil) return;
            var width = Mathf.Min(Screen.width - 32f, 780f);
            var height = 60f + messages.Count * 24f;
            var area = new Rect(16f, Screen.height - height - 16f, width, height);
            GUI.Box(area, GUIContent.none);
            for (var i = 0; i < messages.Count; i++) GUI.Label(new Rect(area.x + 12f, area.y + 8f + i * 24f, width - 24f, 24f), messages[i]);
            var row = new Rect(area.x + 12f, area.yMax - 40f, width - 24f, 28f);
            if (!isOpen) { GUI.Label(row, "Press / to enter a command"); return; }
            GUI.SetNextControlName("WorldCommandInput");
            input = GUI.TextField(row, input, 128);
            if (pendingFocusFrames > 0 && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl("WorldCommandInput");
                var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
                editor.text = input;
                editor.cursorIndex = editor.selectIndex = input.Length;
                pendingFocusFrames--;
            }
        }
    }
}

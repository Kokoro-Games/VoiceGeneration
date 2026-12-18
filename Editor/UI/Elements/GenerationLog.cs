using System;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal sealed class GenerationLog
    {
        const int Capacity = 200;
        const string ExpandedKey = "Kokoro.VoiceGeneration.Foldout.Generation log";
        readonly Foldout generation;
        readonly Foldout section;
        readonly ScrollView history = new ScrollView();
        readonly VisualElement controls = new VisualElement();

        internal GenerationLog(Foldout parent)
        {
            generation = parent;
            section = new Foldout { text = "Log" };
            section.SetValueWithoutNotify(EditorPrefs.GetBool(ExpandedKey, false));
            generation.Add(section);
            controls.AddToClassList("speech-files");
            controls.Add(new Button(Copy) { text = "Copy", tooltip = "Copy the generation log to the clipboard." });
            controls.Add(new Button(Clear) { text = "Clear", tooltip = "Clear this window's generation history." });
            controls.SetEnabled(false);
            section.Add(controls);
            history.AddToClassList("generation-history");
            section.Add(history);
            history.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => ScrollToLatest());
            section.RegisterValueChangedCallback(change =>
            {
                EditorPrefs.SetBool(ExpandedKey, change.newValue);
                ScrollToLatest();
            });
        }

        void Copy()
        {
            EditorGUIUtility.systemCopyBuffer = string.Join(Environment.NewLine,
                history.contentContainer.Children().Cast<Label>().Select(entry => entry.text));
        }

        void Clear()
        {
            history.contentContainer.Clear();
            controls.SetEnabled(false);
        }

        void ScrollToLatest()
        {
            var rows = history.contentContainer;
            if (section.value && rows.childCount > 0)
            {
                history.ScrollTo(rows[rows.childCount - 1]);
            }
        }

        // Pass only controlled status messages, never request text, file paths or raw exceptions.
        internal void Write(string message, HelpBoxMessageType kind = HelpBoxMessageType.None)
        {
            var rows = history.contentContainer;
            if (rows.childCount >= Capacity)
            {
                rows.RemoveAt(0);
            }
            var entry = new Label($"{DateTime.Now:HH:mm:ss}   {message}") { enableRichText = false };
            if (kind == HelpBoxMessageType.Error)
            {
                entry.AddToClassList("generation-error");
                generation.SetValueWithoutNotify(true);
                section.SetValueWithoutNotify(true);
            }
            else if (kind == HelpBoxMessageType.Warning)
            {
                entry.AddToClassList("generation-warning");
            }
            else if (kind == HelpBoxMessageType.Info)
            {
                entry.AddToClassList("generation-success");
            }
            rows.Add(entry);
            controls.SetEnabled(true);
            history.schedule.Execute(ScrollToLatest);
        }

        internal void Failure(string action, Exception error)
        {
            string reason = error switch
            {
                VoiceGenerationException failure => failure.ErrorCode.ToString(),
                TimeoutException => "Request timed out",
                ArgumentException => "Invalid input",
                System.IO.IOException => "File operation failed",
                _ => "See the error message for details"
            };
            Write($"{action} failed · {reason}", HelpBoxMessageType.Error);
        }
    }
}

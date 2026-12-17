#if ENABLE_UIELEMENTS_CONTROLS_MODULE && UNITY_ENABLE_CHECKS
#define ENABLE_RENDERING_DEBUGGER_UI
#endif

#if ENABLE_RENDERING_DEBUGGER_UI

using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Tests;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace UnityEditor.Rendering.Tests
{
    class RenderingDebuggerWindowTests
    {
        const string k_PanelName = "Window Test Panel";

        DebugUI.Panel m_Panel;
        DebugWindow m_Window;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            m_Panel = DebugManager.instance.GetPanel(k_PanelName, createIfNull: true);
            m_Window = EditorWindow.GetWindow<DebugWindow>();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            m_Window.Close();
            DebugManager.instance.RemovePanel(m_Panel);
        }

        [TearDown]
        public void TearDown()
        {
            m_Panel.children.Clear();
        }

        VisualElement FindEditorElement(DebugUI.Widget widget)
        {
            return m_Window.rootVisualElement.Query<VisualElement>().Where(element => element.userData == widget).First();
        }

        static void SetFoldoutsOpened(DebugUI.IContainer container, bool opened)
        {
            foreach (var child in container.children)
            {
                if (child is DebugUI.Foldout foldout)
                    foldout.opened = opened;
                if (child is DebugUI.IContainer childContainer)
                    SetFoldoutsOpened(childContainer, opened);
            }
        }

        // UUM-143743
        [UnityTest]
        public IEnumerator EditorWidgetVisibilityUpdatesAfterRuntimeElementIsCreated()
        {
            bool hidden = false;
            var widget = new DebugUI.BoolField { displayName = "bool widget", getter = () => true, isHiddenCallback = () => hidden };
            m_Panel.children.Add(widget);

            yield return null;

            m_Window.SetSelectedPanel(k_PanelName);
            var editorElement = FindEditorElement(widget);
            Assert.AreEqual(DisplayStyle.Flex, editorElement.style.display.value);

            var runtimeElement = widget.ToVisualElement(DebugUI.Context.Runtime);
            Assert.AreNotSame(editorElement, runtimeElement);

            hidden = true;
            double timeout = EditorApplication.timeSinceStartup + 5.0;
            while (editorElement.style.display.value != DisplayStyle.None && EditorApplication.timeSinceStartup < timeout)
                yield return null;

            Assert.AreEqual(DisplayStyle.None, editorElement.style.display.value);
        }

        [UnityTest]
        public IEnumerator SearchFieldFiltersEditorWidgets()
        {
            var matchingWidget = new DebugUI.IntField { displayName = "Searchable widget", getter = () => 1 };
            var otherWidget = new DebugUI.IntField { displayName = "Other widget", getter = () => 2 };
            m_Panel.children.Add(matchingWidget);
            m_Panel.children.Add(otherWidget);

            yield return null;

            m_Window.SetSelectedPanel(k_PanelName);
            var matchingLabel = FindEditorElement(matchingWidget).Q<TextElement>(className: "debug-window-search-filter-target");
            var searchField = m_Window.rootVisualElement.Q<ToolbarSearchField>("search-field");
            try
            {
                searchField.value = "Searchable";

                double timeout = EditorApplication.timeSinceStartup + 5.0;
                while (!otherWidget.m_IsHiddenBySearchFilter && EditorApplication.timeSinceStartup < timeout)
                    yield return null;

                Assert.IsTrue(otherWidget.m_IsHiddenBySearchFilter);
                Assert.IsFalse(matchingWidget.m_IsHiddenBySearchFilter);
                StringAssert.Contains(UIElementSearchFilter.k_SelectionColorBeginTag, matchingLabel.text);
            }
            finally
            {
                searchField.value = string.Empty;
            }
        }

        [Test]
        public void BuildContextCanOnlyBeReadWhileCreatingVisualElement()
        {
            var widget = new DebugUI.BoolField { displayName = "bool widget", getter = () => true };
            Assert.Throws<InvalidOperationException>(() => _ = widget.buildContext);

            widget.ToVisualElement(DebugUI.Context.Editor);
            Assert.Throws<InvalidOperationException>(() => _ = widget.buildContext);
        }

        // Callbacks that read buildContext after the widget was created throw, and the exception fails the test
        [UnityTest]
        public IEnumerator WidgetCallbacksDoNotReadBuildContext()
        {
            var settingsUI = new DebugDisplaySettingsUI();
            settingsUI.RegisterDebug(DebugPanelDisplaySettings.Instance);
            var runtimeRoot = new VisualElement();
            var windowPosition = m_Window.position;
            try
            {
                yield return null;

                var panel = DebugManager.instance.GetPanel("Debug Panel");
                Assert.IsNotNull(panel);
                SetFoldoutsOpened(panel, true);
                m_Window.SetSelectedPanel("Debug Panel");

                foreach (var widget in panel.children)
                    runtimeRoot.Add(widget.ToVisualElement(DebugUI.Context.Runtime));
                m_Window.rootVisualElement.Add(runtimeRoot);

                yield return null;

                DebugManager.instance.schedulerTracker.SetHierarchyEnabled(DebugUI.Context.Runtime, panel, true);
                m_Window.position = new Rect(windowPosition.x, windowPosition.y, windowPosition.width + 100, windowPosition.height + 100);

                double endTime = EditorApplication.timeSinceStartup + 0.5;
                while (EditorApplication.timeSinceStartup < endTime)
                {
                    m_Window.Repaint();
                    yield return null;
                }
            }
            finally
            {
                runtimeRoot.RemoveFromHierarchy();
                m_Window.position = windowPosition;
                settingsUI.UnregisterDebug();
            }
        }
    }
}

#endif

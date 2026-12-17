#if ENABLE_UIELEMENTS_CONTROLS_MODULE && UNITY_ENABLE_CHECKS
#define ENABLE_RENDERING_DEBUGGER_UI
#endif

#if ENABLE_RENDERING_DEBUGGER_UI

using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace UnityEditor.Rendering.Tests
{
    class RenderingDebuggerSchedulerTrackerTests
    {
        DebugUI.Panel m_FirstPanel;
        DebugUI.Panel m_SecondPanel;

        DebugWindow m_Window;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            m_FirstPanel = DebugManager.instance.GetPanel("First Panel", createIfNull: true);
            m_SecondPanel = DebugManager.instance.GetPanel("Second Panel", createIfNull: true);

            m_Window = EditorWindow.GetWindow<DebugWindow>();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            m_Window.Close();

            DebugManager.instance.RemovePanel(m_SecondPanel);
            DebugManager.instance.RemovePanel(m_FirstPanel);
        }

        [SetUp]
        public void Setup()
        {
        }

        [TearDown]
        public void TearDown()
        {
            m_FirstPanel.children.Clear();
            m_SecondPanel.children.Clear();
        }

        int CountActiveSchedulersForWidget(DebugUI.Widget widget, DebugUI.Context context = DebugUI.Context.Editor, int level = 0)
        {
            int numActive = 0;
            var items = DebugManager.instance.schedulerTracker.GetScheduledItemsDictionary(context);
            Assert.True(items.TryGetValue(widget, out var schedulers));
            foreach (var s in schedulers)
            {
                if (s.isActive)
                    numActive++;
            }

            if (widget is DebugUI.IContainer container)
            {
                foreach (var child in container.children)
                {
                    numActive += CountActiveSchedulersForWidget(child, context, level+1);
                }
            }

            string indent = new string(' ', level * 2);
            Debug.Log($"{widget.panel?.displayName, -14} | {indent}Hierarchy under '{widget.displayName}' has {numActive} active schedulers");
            return numActive;
        }


        static Func<DebugUI.Widget> s_BoolField = () => new DebugUI.BoolField { displayName = "bool widget", getter = () => true };
        static Func<DebugUI.Widget> s_IntField = () => new DebugUI.IntField { displayName = "int widget", getter = () => 42 };
        static Func<DebugUI.Foldout> s_OpenFoldout = () => new DebugUI.Foldout { displayName = "open foldout", opened = true, children = { s_BoolField(), s_IntField() } };
        static Func<DebugUI.Foldout> s_ClosedFoldout = () => new DebugUI.Foldout { displayName = "closed foldout", opened = false, children = { s_BoolField(), s_IntField() } };

        static IEnumerable<TestCaseData> s_SchedulersOnInactivePanelsArePaused_Cases()
        {
            yield return new TestCaseData(s_BoolField, 2).SetName("BoolFieldWidget").Returns(null);
            yield return new TestCaseData(s_IntField, 2).SetName("IntFieldWidget").Returns(null);
            yield return new TestCaseData(s_OpenFoldout, 6).SetName("OpenFoldout").Returns(null);
            yield return new TestCaseData(s_ClosedFoldout, 2).SetName("ClosedFoldout").Returns(null);
        }

        [UnityTest, TestCaseSource(nameof(s_SchedulersOnInactivePanelsArePaused_Cases))]
        public IEnumerator SchedulersOnInactivePanelsArePaused(Func<DebugUI.Widget> createWidget, int expectedNumberOfActiveSchedulersOnActivePanel)
        {
            var firstPanelWidget = createWidget();
            var secondPanelWidget = createWidget();
            m_FirstPanel.children.Add(firstPanelWidget);
            m_SecondPanel.children.Add(secondPanelWidget);

            // One frame of delay - adding a new widget causes DebugWindow to recreate the UI in the next Update,
            // at which point the VisualElements and their schedulers are actually created.
            yield return null;

            m_Window.SetSelectedPanel("First Panel");
            Assert.AreEqual(expectedNumberOfActiveSchedulersOnActivePanel, CountActiveSchedulersForWidget(firstPanelWidget));
            Assert.Zero(CountActiveSchedulersForWidget(secondPanelWidget));

            m_Window.SetSelectedPanel("Second Panel");
            Assert.Zero(CountActiveSchedulersForWidget(firstPanelWidget));
            Assert.AreEqual(expectedNumberOfActiveSchedulersOnActivePanel, CountActiveSchedulersForWidget(secondPanelWidget));
        }

        [UnityTest]
        public IEnumerator SchedulersInsideCollapsedFoldoutsArePaused()
        {
            DebugUI.Foldout foldout = s_OpenFoldout();
            DebugUI.Widget widget = foldout.children[0];
            m_FirstPanel.children.Add(foldout);

            // One frame of delay - adding a new widget causes DebugWindow to recreate the UI in the next Update,
            // at which point the VisualElements and their schedulers are actually created.
            yield return null;

            m_Window.SetSelectedPanel("First Panel");

            Assert.Positive(CountActiveSchedulersForWidget(foldout));
            Assert.Positive(CountActiveSchedulersForWidget(widget));

            foldout.opened = false;

            Assert.Positive(CountActiveSchedulersForWidget(foldout)); // foldout scheduler itself stays active
            Assert.Zero(CountActiveSchedulersForWidget(widget)); // but child widgets are paused

            yield return null;
        }

        // UUM-143743
        [UnityTest]
        public IEnumerator OpeningFoldoutResumesEditorSchedulersAfterRuntimeElementIsCreated()
        {
            DebugUI.Foldout foldout = s_ClosedFoldout();
            DebugUI.Widget widget = foldout.children[0];
            m_FirstPanel.children.Add(foldout);

            yield return null;

            m_Window.SetSelectedPanel("First Panel");
            Assert.Zero(CountActiveSchedulersForWidget(widget));

            var runtimeElement = foldout.ToVisualElement(DebugUI.Context.Runtime);
            m_Window.rootVisualElement.Add(runtimeElement);
            try
            {
                // Runtime foldout is inactive, so opening it only resumes editor children
                foldout.opened = true;
                Assert.Positive(CountActiveSchedulersForWidget(widget));
                Assert.Zero(CountActiveSchedulersForWidget(widget, DebugUI.Context.Runtime));

                foldout.opened = false;
                Assert.Zero(CountActiveSchedulersForWidget(widget));
                Assert.Zero(CountActiveSchedulersForWidget(widget, DebugUI.Context.Runtime));

                // Once the runtime foldout is active, opening resumes children in both contexts
                DebugManager.instance.schedulerTracker.SetEnabled(DebugUI.Context.Runtime, foldout, true);
                foldout.opened = true;
                Assert.Positive(CountActiveSchedulersForWidget(widget));
                Assert.Positive(CountActiveSchedulersForWidget(widget, DebugUI.Context.Runtime));

                foldout.opened = false;
                Assert.Zero(CountActiveSchedulersForWidget(widget));
                Assert.Zero(CountActiveSchedulersForWidget(widget, DebugUI.Context.Runtime));
            }
            finally
            {
                runtimeElement.RemoveFromHierarchy();
            }
        }

        [UnityTest]
        public IEnumerator OpeningFoldoutOnInactivePanelKeepsSchedulersPaused()
        {
            DebugUI.Foldout foldout = s_ClosedFoldout();
            DebugUI.Widget widget = foldout.children[0];
            m_SecondPanel.children.Add(foldout);

            yield return null;

            m_Window.SetSelectedPanel("First Panel");

            foldout.opened = true;
            Assert.Zero(CountActiveSchedulersForWidget(widget));

            m_Window.SetSelectedPanel("Second Panel");
            Assert.Positive(CountActiveSchedulersForWidget(widget));
        }

        [UnityTest]
        public IEnumerator TogglingFoldoutKeepsPinnedValueSchedulersActive()
        {
            var value = new DebugUI.Value { displayName = "value", getter = () => 42 };
            var foldout = new DebugUI.Foldout { displayName = "foldout", opened = true, children = { value } };
            m_FirstPanel.children.Add(foldout);

            yield return null;

            m_Window.SetSelectedPanel("First Panel");

            // Pin the value the same way RuntimePersistentDebugUI does
            var persistentElement = value.ToVisualElement(DebugUI.Context.RuntimePersistent);
            m_Window.rootVisualElement.Add(persistentElement);
            try
            {
                DebugManager.instance.schedulerTracker.SetEnabled(DebugUI.Context.RuntimePersistent, value, true);
                Assert.Positive(CountActiveSchedulersForWidget(value, DebugUI.Context.RuntimePersistent));

                foldout.opened = false;
                Assert.Positive(CountActiveSchedulersForWidget(value, DebugUI.Context.RuntimePersistent));

                foldout.opened = true;
                Assert.Positive(CountActiveSchedulersForWidget(value, DebugUI.Context.RuntimePersistent));
            }
            finally
            {
                persistentElement.RemoveFromHierarchy();
            }
        }
    }
}

#endif

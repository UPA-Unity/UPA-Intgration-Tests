#if ENABLE_UIELEMENTS_CONTROLS_MODULE && UNITY_ENABLE_CHECKS
#define ENABLE_RENDERING_DEBUGGER_UI
#endif

#if ENABLE_RENDERING_DEBUGGER_UI

using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.UIElements;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace UnityEditor.Rendering.Tests
{
    class RenderingDebuggerWindowRepaintTests
    {
        const string k_PanelName = "Window Repaint Test Panel";

        DebugUI.Panel m_Panel;
        DebugWindow m_Window;
        Action m_OriginalRepaintRenderingViews;
        Action m_OnRepaintRenderingViews;
        int m_RepaintRenderingViewsCount;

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

        [SetUp]
        public void SetUp()
        {
            m_RepaintRenderingViewsCount = 0;
            m_OnRepaintRenderingViews = null;
            m_OriginalRepaintRenderingViews = DebugWindow.s_RepaintRenderingViews;
            DebugWindow.s_RepaintRenderingViews = () =>
            {
                m_RepaintRenderingViewsCount++;
                m_OnRepaintRenderingViews?.Invoke();
            };
        }

        [TearDown]
        public void TearDown()
        {
            DebugWindow.s_RepaintRenderingViews = m_OriginalRepaintRenderingViews;
            m_Panel.children.Clear();
        }

        static IEnumerator WaitUntil(Func<bool> condition, double timeoutSeconds = 5.0)
        {
            double timeout = EditorApplication.timeSinceStartup + timeoutSeconds;
            while (!condition() && EditorApplication.timeSinceStartup < timeout)
                yield return null;
        }

        VisualElement FindEditorElement(DebugUI.Widget widget)
        {
            return m_Window.rootVisualElement.Q<VisualElement>(name: widget.displayName);
        }

        [UnityTest]
        public IEnumerator ToggleChangeRepaintsRenderingViewsWithNewValue()
        {
            bool storedValue = false;
            bool storedValueAtRepaint = false;
            var widget = new DebugUI.BoolField { displayName = "bool widget", getter = () => storedValue, setter = value => storedValue = value };
            m_Panel.children.Add(widget);

            yield return null;

            m_Window.SetSelectedPanel(k_PanelName);
            var toggle = (BaseField<bool>)FindEditorElement(widget);
            m_RepaintRenderingViewsCount = 0;
            m_OnRepaintRenderingViews = () => storedValueAtRepaint = storedValue;

            toggle.value = true;
            yield return WaitUntil(() => m_RepaintRenderingViewsCount > 0);

            Assert.Greater(m_RepaintRenderingViewsCount, 0);
            Assert.IsTrue(storedValueAtRepaint);
        }

        [UnityTest]
        public IEnumerator SliderChangeRepaintsRenderingViewsWithNewValue()
        {
            float storedValue = 0f;
            float storedValueAtRepaint = 0f;
            var widget = new DebugUI.FloatField
            {
                displayName = "float widget",
                getter = () => storedValue,
                setter = value => storedValue = value,
                min = () => 0f,
                max = () => 1f,
            };
            m_Panel.children.Add(widget);

            yield return null;

            m_Window.SetSelectedPanel(k_PanelName);
            var slider = (BaseField<float>)FindEditorElement(widget);
            Assert.IsInstanceOf<Slider>(slider);
            m_RepaintRenderingViewsCount = 0;
            m_OnRepaintRenderingViews = () => storedValueAtRepaint = storedValue;

            slider.value = 0.5f;
            yield return WaitUntil(() => m_RepaintRenderingViewsCount > 0);

            Assert.Greater(m_RepaintRenderingViewsCount, 0);
            Assert.AreEqual(0.5f, storedValueAtRepaint);
        }

        [UnityTest]
        public IEnumerator ResetRepaintsRenderingViewsWithResetValue()
        {
            bool storedValue = true;
            bool storedValueAtRepaint = true;
            var resetData = new ResetTestData(() => storedValue = false);
            DebugManager.instance.RegisterData(resetData);
            m_Panel.children.Add(new DebugUI.BoolField { displayName = "bool widget", getter = () => storedValue, setter = value => storedValue = value });
            try
            {
                yield return null;

                m_RepaintRenderingViewsCount = 0;
                m_OnRepaintRenderingViews = () => storedValueAtRepaint = storedValue;

                m_Window.ResetClicked();

                Assert.Greater(m_RepaintRenderingViewsCount, 0);
                Assert.IsFalse(storedValueAtRepaint);
            }
            finally
            {
                DebugManager.instance.UnregisterData(resetData);
            }
        }

        class ResetTestData : IDebugData
        {
            readonly Action m_Reset;

            public ResetTestData(Action reset)
            {
                m_Reset = reset;
            }

            public Action GetReset() => m_Reset;
        }

        [UnityTest]
        public IEnumerator ValueRefreshDoesNotRepaintRenderingViews()
        {
            int getterCallCount = 0;
            m_Panel.children.Add(new DebugUI.Value { displayName = "value widget", getter = () => ++getterCallCount, refreshRate = 0.01f });

            yield return null;

            m_Window.SetSelectedPanel(k_PanelName);
            m_RepaintRenderingViewsCount = 0;
            int getterCallCountAtStart = getterCallCount;
            yield return WaitUntil(() => getterCallCount > getterCallCountAtStart + 2);

            Assert.Greater(getterCallCount, getterCallCountAtStart + 2);
            Assert.AreEqual(0, m_RepaintRenderingViewsCount);
        }

        [UnityTest]
        public IEnumerator SearchFieldChangeDoesNotRepaintRenderingViews()
        {
            m_Panel.children.Add(new DebugUI.IntField { displayName = "int widget", getter = () => 1 });

            yield return null;

            m_Window.SetSelectedPanel(k_PanelName);
            var searchField = m_Window.rootVisualElement.Q<ToolbarSearchField>("search-field");
            m_RepaintRenderingViewsCount = 0;
            try
            {
                searchField.value = "int";
                yield return WaitUntil(() => m_RepaintRenderingViewsCount > 0, timeoutSeconds: 0.5);

                Assert.AreEqual(0, m_RepaintRenderingViewsCount);
            }
            finally
            {
                searchField.value = string.Empty;
            }
        }
    }
}

#endif

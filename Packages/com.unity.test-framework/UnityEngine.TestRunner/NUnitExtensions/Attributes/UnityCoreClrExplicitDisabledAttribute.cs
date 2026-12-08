#pragma warning disable CS0809 // Obsolete member 'member' overrides non-obsolete member 'member'

using System;
using System.ComponentModel;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace UnityEngine.TestTools
{
    /// <summary>
    /// Use this attribute to disable tests on CoreCLR unless they are explicitly named to run.
    ///
    /// You can use this attribute on the test method, test class, or test assembly level.
    ///
    /// </summary>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// using UnityEngine;
    /// using UnityEngine.TestTools;
    /// using NUnit.Framework;
    ///
    /// [TestFixture]
    /// public class TestClass
    /// {
    ///     [Test]
    ///     [UnityCoreClrExplicitDisabled]
    ///     public void TestMethod()
    ///     {
    ///         Assert.AreEqual(Application.platform, RuntimePlatform.WindowsPlayer);
    ///     }
    /// }
    /// ]]>
    /// </code>
    /// </example>

    [Obsolete("Internal use only. This attribute is only intended for use during the implementation of CoreCLR support in Unity.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Assembly, AllowMultiple = false, Inherited = true)]
    public class UnityCoreClrExplicitDisabledAttribute : IgnoreAttribute
    {
        private readonly string Category = "DisabledCoreClrOnly";

        public UnityCoreClrExplicitDisabledAttribute(string jiraTicket)
            : this(jiraTicket, "Disabled for CoreCLR. Will run when explicitly named.")
        {
        }

        public UnityCoreClrExplicitDisabledAttribute(string jiraTicket, string reason) : base($"{reason}\nSee {jiraTicket} for more details.")
        {
            if (string.IsNullOrEmpty(jiraTicket) || !jiraTicket.Contains("jira", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("No jira issue referenced. Must reference a jira issue.", nameof(jiraTicket));
        }

        public UnityCoreClrExplicitDisabledAttribute(string jiraTicket, string reason, string category) : this(jiraTicket, reason)
        {
            Category = category;
        }
    }
}

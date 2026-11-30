using System;
using NUnit.Framework;

namespace Adamantium.UI.WebView.Tests;

/// <summary>What every test of the assembly runs with: the keys Chromium encrypts cookies with stay in the test's
/// profile, so no Keychain prompt comes over the user's work.</summary>
[SetUpFixture]
public sealed class WebViewTestRun
{
    [OneTimeSetUp]
    public void KeepSecretsInTheProfile() =>
        Environment.SetEnvironmentVariable(ApplicationData.SecretsInFolderVariable, "1");
}

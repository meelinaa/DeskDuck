using System.Runtime.CompilerServices;
using DeskDuck.Core.Localization;

namespace DeskDuck.TestSupport;

/// <summary>
/// Sets a fixed language before the first test. Otherwise, the checked texts would depend on the
/// language of the computer. This file is part of every test project.
/// </summary>
internal static class TestLanguage
{
    [ModuleInitializer]
    internal static void Initialize() => AppLanguage.Apply("de");
}

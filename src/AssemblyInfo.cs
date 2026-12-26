using System.Reflection;

[assembly: AssemblyTitle("Chat Account Switcher")]
[assembly: AssemblyCompany("Envesko")]
[assembly: AssemblyVersion("0.3.0.0")]
[assembly: AssemblyFileVersion("0.3.0.5")]
[assembly: AssemblyInformationalVersion("0.3.0-preview.5")]
#if SETUP_NATIVE
[assembly: AssemblyProduct("Chat Account Switcher Setup")]
[assembly: AssemblyDescription("Install, repair or remove Chat Account Switcher for this Windows account")]
#elif SETUP_PREVIEW
[assembly: AssemblyProduct("Chat Account Switcher Setup Preview")]
[assembly: AssemblyDescription("Offline setup using sample files only")]
#elif NATIVE
[assembly: AssemblyProduct("Chat Account Switcher for Windows")]
[assembly: AssemblyDescription("Manage separate ChatGPT Desktop profiles with Chat Account Switcher")]
#else
[assembly: AssemblyProduct("Chat Account Switcher Preview")]
[assembly: AssemblyDescription("Offline demonstration with sample profiles")]
#endif

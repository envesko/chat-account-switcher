using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Compile the same expectations into each guest driver. The host checks the
// staged bytes with reflection-only metadata before starting a guest.
internal static class GuestProduct {
    public const string Manager="Chat Account Switcher";
#if PREVIEW4
    // The earlier release supports metadata checks only. No windows run.
    public const string Product="Profile Manager Setup";
#else
    public const string Product="Chat Account Switcher Setup";
#endif
    public const string Caption=Manager+" Setup";

    public static void CheckMetadata(Assembly app){
        var product=app.GetCustomAttributesData().SingleOrDefault(a=>
            a.AttributeType.FullName==typeof(AssemblyProductAttribute).FullName);
        var programs=new[]{"Payload.ChatDual.exe","Payload.ProfileManager.exe","Payload.Recovery.exe","Payload.ThreadGuard.exe"};
        if(product==null || !Product.Equals(product.ConstructorArguments[0].Value) ||
           app.EntryPoint?.DeclaringType?.Name!="SetupApp" || app.GetType("LegacyLease")==null ||
           !app.GetManifestResourceNames().OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(programs))
            throw new InvalidDataException("Expected the native setup candidate and its four embedded programs.");
    }

    internal static void CheckNative(Assembly app){
        CheckMetadata(app);
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        if(!false.Equals(app.GetType("SetupPayload")?.GetProperty("Preview",flags)?.GetValue(null)))
            throw new InvalidDataException("Expected native setup, not the offline demo.");
    }
}

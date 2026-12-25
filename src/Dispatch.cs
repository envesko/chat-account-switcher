using System;

// A queued packaged launch can follow a compatibility check and a slow first
// window. Keep recovery and navigation waits aligned with those two stages.
internal static class LaunchTiming {
    internal const int StartQueueMs=30000, ActivationMs=25000, PackagedQueueMs=70000;
    internal const int BootstrapMs=StartQueueMs+ActivationMs+5000;
    internal const int CheckSeconds=PackagedQueueMs/1000+40;
    internal const int WindowSeconds=CheckSeconds+30;
}

internal struct Snapshot {
    internal readonly ProfileStatus Status;
    internal readonly string Stamp;
    internal Snapshot(ProfileStatus status,string stamp=null){ Status=status; Stamp=stamp; }
    internal bool CanChoose(Handoff link) => Status==ProfileStatus.Running ||
        (Status==ProfileStatus.Closed && !link.RequiresRunning);
    internal bool Same(Snapshot other) => Status==ProfileStatus.Running && !string.IsNullOrEmpty(Stamp)
        && other.Status==ProfileStatus.Running && Stamp==other.Stamp;
}

// Separate routing decisions from Windows so simulated tests cannot start Desktop.
internal interface IProfile {
    Snapshot Inspect();
    bool Launch();
    Snapshot WaitForOpen();
    bool Forward(Snapshot expected,string destination);
}
internal static class Dispatch {
    internal static Outcome Send(string input,Snapshot shown,IProfile profile) {
        Handoff link=Links.Read(input);
        if(link.Initial!=Outcome.Prompt)return link.Initial;
        if(!shown.CanChoose(link))return Outcome.Unavailable;
        Snapshot current=profile.Inspect();
        if(link.RequiresRunning && !shown.Same(current))return Outcome.ProfileChanged;
        if(!current.CanChoose(link))return Outcome.Unavailable;
        if(!link.RequiresRunning && (link.Destination==null || current.Status==ProfileStatus.Closed)){
            if(!profile.Launch())return Outcome.LaunchFailed;
            if(link.Destination==null)
                return Outcome.LaunchRequested;
            current=profile.WaitForOpen();
            if(current.Status!=ProfileStatus.Running)return Outcome.Unconfirmed;
        }
        // Only a connector return can carry the original URL. Every other
        // destination is reconstructed from the local navigation rules.
        string target=link.Intent==Intent.Reconnect?input:link.Destination;
        if(target==null || !profile.Forward(current,target))return Outcome.Unconfirmed;
        return link.Intent==Intent.Reconnect?Outcome.CallbackSent:Outcome.NavigationSent;
    }
}

internal static class Feedback {
    internal static bool Describe(Outcome result,Intent intent,string profile,out string title,out string message) {
        switch(result){
        case Outcome.Denied:
            title="Access wasn’t granted";
            message="The app didn’t receive permission. Start again from ChatGPT if you want to connect it.";
            return true;
        case Outcome.Cancelled:
            title="Connection canceled";
            message="No action is needed. To try again, start a new connection from the original profile.";
            return true;
        case Outcome.Expired:
            title="Connection request expired";
            message="Start a new connection in the original profile. The previous link can no longer be used.";
            return true;
        case Outcome.ProviderError:
            title="Couldn’t finish connecting";
            message="The connection service reported an error. Start again from the original profile.";
            return true;
        case Outcome.ProfileChanged:
            title="Profile no longer available";
            message=profile+" closed, restarted or stopped responding. Nothing was forwarded. Try again from that profile.";
            return true;
        case Outcome.LaunchFailed:
        case Outcome.Unavailable:
            title="Couldn’t open "+profile;
            message=ProfileUI.OpenHelp(profile);
            return true;
        case Outcome.Unconfirmed:
            if(intent==Intent.Reconnect){
                title="Connection unconfirmed";
                message="Check "+profile+" before trying again. If the app is still disconnected, start a new connection there.";
            }else if(intent==Intent.Connections){
                title="Check Connections";
                message="Open Settings in "+profile+" and check Connections to see whether the device is connected.";
            }else{
                title="Couldn’t confirm navigation";
                message="Check the "+profile+" window. If the page didn’t open, navigate there from within ChatGPT.";
            }
            return true;
        default: title=message=null;return false;
        }
    }
}

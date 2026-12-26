using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class IsolatedCodex
{
	private const string Family = "OpenAI.Codex_2p2nqsd0c76g0";

	private const string Conflict = "A ChatGPT window is open outside Chat Account Switcher. Finish your work and quit that window before opening another profile.";

	private const StringComparison Eq = StringComparison.OrdinalIgnoreCase;

	private const string CheckRevision = "isolation-dual-v1/";

	private const string Unsupported = "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.";

	private static readonly string BaseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Envesko");
    // The shortcut names a launcher, never a directory supplied on the command line.
    // Only an active catalog entry with the matching marker can claim this folder.
    private static readonly string Root = Path.GetDirectoryName(Application.ExecutablePath);
    private static Profile selected;

    private static readonly string Home = Path.Combine(Root, "Home");

	private static readonly string UI = Path.Combine(Root, "DesktopData");

	private static readonly string State = Path.Combine(Root, "desktop.pid");

	private static readonly string Note = Path.Combine(Root, "launch-status.txt");

	private static readonly string Checked = Path.Combine(Root, "compatible-package.txt");

	private static readonly string Self = Path.Combine(Root, "ChatDual.exe");

	private static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetCurrentPackageFamilyName(ref uint length, StringBuilder output);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetCurrentPackagePath(ref uint length, StringBuilder output);

	[DllImport("user32.dll")]
	private static extern bool ShowWindowAsync(IntPtr handle, int cmd);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(IntPtr handle);

	private static void Guard(bool value, string reason)
	{
		if (!value)
		{
			throw new InvalidOperationException(reason);
		}
	}

	private static string Identity(bool path)
	{
		uint length = 32768u;
		StringBuilder stringBuilder = new StringBuilder((int)length);
		int num = (path ? GetCurrentPackagePath(ref length, stringBuilder) : GetCurrentPackageFamilyName(ref length, stringBuilder));
		Guard(num == 0, "The Store package context is unavailable.");
		return stringBuilder.ToString();
	}

	private static void Regular(string path, bool directory)
	{
		FileAttributes attributes = File.GetAttributes(path);
		Guard((attributes & FileAttributes.ReparsePoint) == 0 && directory == ((attributes & FileAttributes.Directory) != 0), "An isolated storage path was redirected. Nothing was opened.");
	}

	private static void CheckProfile()
	{
		Guard(string.Equals(Application.ExecutablePath, Self, StringComparison.OrdinalIgnoreCase), "Run the installed shortcut.");
        Regular(BaseDir, true);
        var catalog = new Catalog(BaseDir);
        var current = catalog.Active.SingleOrDefault(p => string.Equals(p.Root(BaseDir), Root, Eq));
        Guard(current != null && (selected == null || current.Id == selected.Id),
              "This shortcut no longer belongs to an active profile. Open the profile manager to check it.");
        Regular(Self, false);
        Regular(Path.Combine(Root, "Profile.ico"), false);
        Guard(catalog.ValidateStorage(current), "Check this profile's storage in the profile manager.");
		string[] array2 = new string[3] { State, Note, Checked };
		foreach (string path3 in array2)
		{
			if (File.Exists(path3))
			{
				Regular(path3, directory: false);
			}
		}
		string[] array3 = new string[2] { Home, UI };
		foreach (string path4 in array3)
		{
			foreach (string item in Directory.EnumerateFileSystemEntries(path4))
			{
				Guard((File.GetAttributes(item) & FileAttributes.ReparsePoint) == 0, "An isolated profile entry is a link. Check the profile before opening Desktop.");
			}
		}
        selected = current;
	}

	private static void Status(string message)
	{
		File.WriteAllText(Note, DateTime.UtcNow.ToString("o") + " " + message + Environment.NewLine);
	}

	private static ProcessStartInfo Child(string program, string args)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(program, args);
		processStartInfo.WorkingDirectory = Root;
		processStartInfo.UseShellExecute = false;
		processStartInfo.CreateNoWindow = true;
		processStartInfo.EnvironmentVariables.Clear();
		string[] array = new string[33]
		{
			"SystemRoot", "SystemDrive", "windir", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "ProgramData", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432",
			"ComSpec", "Path", "PATHEXT", "LOCALAPPDATA", "APPDATA", "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "USERNAME", "USERDOMAIN",
			"PUBLIC", "ALLUSERSPROFILE", "TEMP", "TMP", "OS", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS", "COMPUTERNAME", "SESSIONNAME", "LOGONSERVER",
			"OneDrive", "PSModulePath", "DriverData"
		};
		foreach (string text in array)
		{
			string environmentVariable = Environment.GetEnvironmentVariable(text);
			if (!string.IsNullOrEmpty(environmentVariable))
			{
				processStartInfo.EnvironmentVariables[text] = environmentVariable;
			}
		}
		processStartInfo.EnvironmentVariables["CODEX_HOME"] = Home;
		processStartInfo.EnvironmentVariables["CODEX_SQLITE_HOME"] = Home;
		processStartInfo.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] = UI;
		processStartInfo.EnvironmentVariables["CODEX_APP_SERVER_USE_LOCAL_DAEMON"] = "0";
		processStartInfo.EnvironmentVariables["CODEX_APP_SERVER_FORCE_CLI"] = "1";
		return processStartInfo;
	}

	private static Process FindExisting(string exe)
    {
        const string error = Conflict;
        // Focusing a known window starts no process. Verify that window independently
        // of short-lived helpers belonging to other profiles.
        string identity=Catalog.DesktopState(Root);
        if (File.Exists(identity))
        {
            string saved = File.ReadAllText(identity).Trim();
            int id;
            if (int.TryParse(saved.Split(' ')[0], out id) && id > 0)
            using (var lookup = new System.Management.ManagementObjectSearcher(
                "SELECT CommandLine,ExecutablePath FROM Win32_Process WHERE ProcessId=" + id))
            using (var matches = lookup.Get())
            foreach (System.Management.ManagementObject match in matches)
            {
                if (!string.Equals(match["ExecutablePath"] as string, exe, Eq)
                    || (match["CommandLine"] as string) != Command(exe, Root)) continue;
                var proc=Process.GetProcessById(id);
                try{
                    Guard(saved == id + " " + proc.StartTime.ToUniversalTime().Ticks, error);
                    return proc;
                }catch{proc.Dispose();throw;}
            }
        }
        var parents = new Dictionary<int,int>();
        var roots = new Dictionary<int,string>();
        var catalog = new Catalog(BaseDir);
        var known = catalog.Active.ToDictionary(p => Command(exe, p.Root(BaseDir)), StringComparer.Ordinal);
        foreach (var row in AccountProcesses.Desktop())
        {
            int id = Convert.ToInt32(row["ProcessId"]);
            Guard(string.Equals(row["ExecutablePath"] as string, exe, Eq), error);
            string cmd = row["CommandLine"] as string;
            Guard(!string.IsNullOrEmpty(cmd), error);
            if (cmd.Contains(" --type="))
            {
                parents.Add(id, Convert.ToInt32(row["ParentProcessId"]));
                continue;
            }
            Guard(known.TryGetValue(cmd, out var profile), error);
            string dir = profile.Root(BaseDir);
            Guard(!roots.ContainsValue(dir), error);
            string state = Catalog.DesktopState(dir);
            Guard(catalog.ValidateStorage(profile), error);
            Regular(state, false);
            using (var proc = Process.GetProcessById(id))
                Guard(File.ReadAllText(state).Trim() == id + " " + proc.StartTime.ToUniversalTime().Ticks, error);
            roots.Add(id, dir);
        }
        foreach (int id in parents.Keys)
        {
            int current = id;
            for (int i=0; i<parents.Count && parents.ContainsKey(current); i++)
                current = parents[current];
            Guard(roots.ContainsKey(current), error);
        }
        Guard(!roots.Values.Contains(Root, StringComparer.OrdinalIgnoreCase), error);
        return null;
    }

    static void Focus(Process proc){
        IntPtr handle=proc.MainWindowHandle;
        if(handle!=IntPtr.Zero){
            ShowWindowAsync(handle,9);
            SetForegroundWindow(handle);
        }
        TaskbarProfile.Apply(proc,Root,selected.Id,selected.Name);
        Status("isolated-already-open");
    }

    private static string Command(string exe, string dir)
    {
        return "\"" + exe + "\" --user-data-dir=\"" + Path.Combine(dir, "DesktopData") + "\"";
    }

    static bool StopNewChild(Process child){
        try{
            if(child.HasExited)return true;
            child.Kill();
            return child.WaitForExit(2000);
        }catch(System.ComponentModel.Win32Exception){return false;}
        catch(InvalidOperationException){return false;}
    }

    static void Publish(string pending,string state){
        if(Integration.Exists(state))File.Replace(pending,state,null);
        else File.Move(pending,state);
    }

    // The per-session mutex queues shortcuts. The catalog file writer also
    // covers another session of the same account, archive and removal.
    internal static Process StartProfile(Catalog catalog,Func<Process> find,Func<Process> spawn,string state,out bool started){
        using(catalog.Writer()){
            var existing=find();
            started=existing==null;
            if(!started)return existing;
            string pending=state+".pending";
            // The scan under the writer ruled out a live instance. An old
            // staging file may be incomplete, so never promote it to desktop.pid.
            if(Integration.Exists(pending))File.Delete(pending);
            Process process=null;
            bool created=false;
            try{
                using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;
                    process=spawn();
                    Guard(process!=null,"Desktop did not start.");
                    var stamp=Encoding.ASCII.GetBytes(process.Id+" "+process.StartTime.ToUniversalTime().Ticks);
                    output.Write(stamp,0,stamp.Length);
                    output.Flush(true);
                }
                Publish(pending,state);
                return process;
            }catch{
                // Never terminate a process found by a scan. Keep the staged
                // identity for verification if this child cannot be stopped.
                bool stopped=process==null || StopNewChild(process);
                process?.Dispose();
                if(created && stopped){
                    try{File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
                throw;
            }
        }
    }

    private static void Packaged(bool checkOnly)
	{
		Guard(Identity(path: false) == "OpenAI.Codex_2p2nqsd0c76g0", "Unexpected application package.");
		string text = Identity(path: true);
		string text2 = Path.Combine(text, "app", "ChatGPT.exe");
		Regular(text2, directory: false);
        if(!checkOnly && File.Exists(Catalog.DesktopState(Root))){
            using(var existing=FindExisting(text2)){
                if(existing!=null){Focus(existing);return;}
            }
        }
		CheckPackage(text, checkOnly);
		if (checkOnly)
		{
			Status("compatibility-verified");
			return;
		}
        using Process process=StartProfile(new Catalog(BaseDir),
            ()=>{CheckProfile();return FindExisting(text2);},
            ()=>Process.Start(Child(text2,"--user-data-dir=\""+UI+"\"")),State,out bool started);
        if(!started){Focus(process);return;}
		Guard(!process.WaitForExit(1600), "Desktop closed during startup. Leave the shared app closed while checking the profile.");
		TaskbarProfile.Apply(process, Root, selected.Id, selected.Name);
        Status("isolated-started");
	}

	private static void Bootstrap(bool checkOnly)
	{
		if (!checkOnly && !File.Exists(Path.Combine(BaseDir, "ChatGPT Launchers", "recovery.off")))
		{
			string watcher = Path.Combine(BaseDir, "ChatGPT Launchers", "Recovery.exe");
			try
			{
				Regular(Path.GetDirectoryName(watcher), true);
				Regular(watcher, false);
				using (Process monitor = Process.Start(Child(watcher, ""))) { }
			}
			catch (Exception)
			{
				ProfileUI.Explain("Automatic recovery is off", "You can still open this profile. After a ChatGPT update, reopen it using its shortcut.", true);
			}
		}
		Status("starting-package");
		string program = Path.Combine(Win, "System32\\WindowsPowerShell\\v1.0\\powershell.exe");
		string text = "$ErrorActionPreference='Stop'; $p=@(Get-AppxPackage -Name OpenAI.Codex); if($p.Count -ne 1 -or $p[0].PackageFamilyName -cne 'OpenAI.Codex_2p2nqsd0c76g0' -or $p[0].Status -ne 'Ok' -or $p[0].SignatureKind -ne 'Store'){exit 31}; Invoke-CommandInDesktopPackage -PackageFamilyName $p[0].PackageFamilyName -AppId App -Command $env:ISOLATED_LAUNCHER -Args '" + (checkOnly ? "--packaged-check" : "--packaged") + "' -PreventBreakaway";
		ProcessStartInfo processStartInfo = Child(program, "-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + text + "\"");
		processStartInfo.EnvironmentVariables["ISOLATED_LAUNCHER"] = Self;
		processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
		using (Process process = Process.Start(processStartInfo))
		{
			Guard(process?.WaitForExit(LaunchTiming.ActivationMs) ?? false, "The package launch has not been confirmed. Wait before trying again.");
			Guard(process.ExitCode == 0, "Windows could not activate the isolated package.");
		}
	}

	internal static void RunSerialized(Mutex gate, int timeoutMs, Action launch)
	{
		try
		{
			Guard(gate.WaitOne(timeoutMs), "Another ChatGPT profile is still starting. Wait for it to finish, then try this shortcut again.");
		}
		catch (AbandonedMutexException)
		{
			// The previous owner exited. We now own the mutex and must recheck the profile.
		}
		try { launch(); }
		finally { gate.ReleaseMutex(); }
	}

	[STAThread]
	public static int Main(string[] args)
	{
		bool checkedProfile = false;
		bool checkOnly = args.Length == 1 && (args[0] == "--check" || args[0] == "--packaged-check");
		bool packaged = args.Length == 1 && (args[0] == "--packaged" || args[0] == "--packaged-check");
		try
		{
			using var maintenance = Catalog.UseInstallation(BaseDir);
			CheckProfile();
			checkedProfile = true;
			Guard(args.Length == 0 || checkOnly || packaged, "This shortcut does not accept links or conversation IDs.");
			string name = packaged ? @"Local\Envesko.CodexIsolated.Child.20261220" : @"Local\Envesko.CodexIsolated.Start.20261220";
			using var gate = new Mutex(false, name);
			// Activation waits up to 25s. A cold packaged launch can spend 32s
			// checking compatibility and another 32s waiting for its first window.
			RunSerialized(gate, packaged ? LaunchTiming.PackagedQueueMs : LaunchTiming.StartQueueMs, () =>
			{
				CheckProfile();
				if (packaged) Packaged(checkOnly);
				else Bootstrap(checkOnly);
			});
			return 0;
		}
		catch (Exception ex3)
		{
			string text = ((ex3 is InvalidOperationException) ? ex3.Message : ("Isolated Desktop could not open. No fallback to the shared profile was attempted. (" + ex3.GetType().Name + ")"));
			if (checkedProfile)
			{
				try
				{
					Status("blocked " + text);
				}
				catch
				{
				}
			}
			if (!checkOnly)
			{
				string name = selected?.Name ?? "this profile";
                string help = text == Conflict ? ProfileUI.ConflictHelp :
                    text == Unsupported ? "Windows may still be updating ChatGPT. Wait for it to finish, then try this shortcut again." :
                    ex3 is FileNotFoundException || ex3 is DirectoryNotFoundException ? "A required file or folder is missing. Check the shortcut and profile folder before trying again." :
                    ex3 is InvalidOperationException ? text : "Check that the profile folder is available and try its shortcut again.";
                ProfileUI.Explain("Couldn't open " + name, help);
			}
			return 1;
		}
	}

	private static void CheckPackage(string install, bool force)
	{
		string text = Path.Combine(install, "app", "resources");
		string text2 = Path.Combine(text, "codex.exe");
		string text3 = Path.Combine(text, "app.asar");
		Regular(text, directory: true);
		Regular(text2, directory: false);
		Regular(text3, directory: false);
		string text4 = "isolation-dual-v1/" + Path.GetFileName(install);
		if (!force && File.Exists(Checked) && File.ReadAllText(Checked) == text4)
		{
			return;
		}
		Status("checking-package");
		CheckDesktopOptions(text3);
		string text5 = Path.Combine(Root, "probe-" + Guid.NewGuid().ToString("N"));
		Guard(!Directory.Exists(text5) && !File.Exists(text5), "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
		Directory.CreateDirectory(text5);
		try
		{
			Regular(text5, directory: true);
			ProbeServer(text2, text5);
		}
		finally
		{
			ClearProbe(text5, text5);
		}
		File.WriteAllText(Checked, text4);
	}

	private static void CheckDesktopOptions(string app)
	{
		HashSet<string> hashSet = new HashSet<string>();
		hashSet.Add("CODEX_ELECTRON_USER_DATA_PATH");
		hashSet.Add("CODEX_HOME");
		hashSet.Add("CODEX_SQLITE_HOME");
		HashSet<string> hashSet2 = hashSet;
		byte[] array = new byte[262144];
		string text = "";
		using (FileStream fileStream = File.OpenRead(app))
		{
			int count;
			while (hashSet2.Count != 0 && (count = fileStream.Read(array, 0, array.Length)) != 0)
			{
				string part = text + Encoding.ASCII.GetString(array, 0, count);
				hashSet2.RemoveWhere((string k) => part.Contains(k));
				text = part.Substring(Math.Max(0, part.Length - 64));
			}
		}
		Guard(hashSet2.Count == 0, "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
	}

	private static void ProbeServer(string server, string scratch)
	{
		string text = Path.Combine(scratch, "home");
		string text2 = Path.Combine(scratch, "sqlite");
		string text3 = Path.Combine(scratch, "user");
		string text4 = Path.Combine(scratch, "tmp");
		string text5 = Path.Combine(text3, "AppData", "Local");
		string text6 = Path.Combine(text3, "AppData", "Roaming");
		string[] array = new string[5] { text, text2, text5, text6, text4 };
		foreach (string path in array)
		{
			Directory.CreateDirectory(path);
		}
		ProcessStartInfo processStartInfo = Child(server, "--no-daemon -c analytics.enabled=false -c check_for_update_on_startup=false -c features.memories=false -c features.shell_snapshot=false -c model_provider=\\\"local_fixture\\\" -c \"model_providers.local_fixture={name=\\\"Local fixture\\\",base_url=\\\"http://127.0.0.1:1/v1\\\",wire_api=\\\"responses\\\"}\" app-server --stdio");
		processStartInfo.WorkingDirectory = scratch;
		StringDictionary environmentVariables = processStartInfo.EnvironmentVariables;
		environmentVariables.Remove("OneDrive");
		string value = (environmentVariables["HOME"] = text3);
		environmentVariables["USERPROFILE"] = value;
		environmentVariables["HOMEDRIVE"] = Path.GetPathRoot(text3).TrimEnd('\\');
		environmentVariables["HOMEPATH"] = text3.Substring(environmentVariables["HOMEDRIVE"].Length);
		environmentVariables["LOCALAPPDATA"] = text5;
		environmentVariables["APPDATA"] = text6;
		string value2 = (environmentVariables["TEMP"] = text4);
		environmentVariables["TMP"] = value2;
		environmentVariables["CODEX_HOME"] = text;
		environmentVariables["CODEX_SQLITE_HOME"] = text2;
		environmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] = Path.Combine(scratch, "ui");
		environmentVariables["DO_NOT_TRACK"] = "1";
		bool flag = (processStartInfo.RedirectStandardError = true);
		bool redirectStandardInput = (processStartInfo.RedirectStandardOutput = flag);
		processStartInfo.RedirectStandardInput = redirectStandardInput;
		processStartInfo.StandardOutputEncoding = Encoding.UTF8;
		using (Process process = Process.Start(processStartInfo))
		{
			Guard(process != null, "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
			try
			{
				process.BeginErrorReadLine();
				Task<string> task = process.StandardOutput.ReadLineAsync();
				byte[] bytes = Encoding.ASCII.GetBytes("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"profile_check\",\"title\":\"Profile check\",\"version\":\"1.0.0\"},\"capabilities\":{}}}\n{\"method\":\"initialized\"}\n");
				process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
				process.StandardInput.BaseStream.Flush();
                Guard(task.Wait(15000) && !string.IsNullOrEmpty(task.Result), Unsupported);
                var drain = process.StandardOutput.ReadToEndAsync();
                process.StandardInput.Close();
				Guard(process.WaitForExit(15000) && process.ExitCode == 0 && drain.Wait(2000), "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
				Guard(ReportsHome(task.Result + Environment.NewLine + drain.Result, text), "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
			}
			finally
			{
				if (!process.HasExited)
				{
					process.Kill();
					process.WaitForExit(3000);
				}
			}
		}
		Guard(!Directory.Exists(Path.Combine(text3, ".codex")) && Directory.GetFiles(text, "state_*.sqlite").Length == 0 && Directory.GetFiles(text2, "state_*.sqlite").Length != 0, "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
	}

	private static bool ReportsHome(string text, string expected)
	{
		JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
		string[] array = text.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string input in array)
		{
			Dictionary<string, object> dictionary = javaScriptSerializer.Deserialize<Dictionary<string, object>>(input);
			if (dictionary.TryGetValue("id", out var value) && object.Equals(value, 1) && dictionary.TryGetValue("result", out var value2))
			{
				if (!(value2 is Dictionary<string, object> dictionary2) || !dictionary2.TryGetValue("codexHome", out var value3) || !(value3 is string))
				{
					return false;
				}
				string text2 = (string)value3;
				if (text2.StartsWith("\\\\?\\", StringComparison.OrdinalIgnoreCase))
				{
					text2 = text2.Substring(4);
				}
				return string.Equals(Path.GetFullPath(text2), expected, StringComparison.OrdinalIgnoreCase);
			}
		}
		return false;
	}

	private static void ClearProbe(string scratch, string folder)
	{
		string fullPath = Path.GetFullPath(folder);
		Guard(Path.GetDirectoryName(scratch) == Root && Path.GetFileName(scratch).StartsWith("probe-", StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(Path.GetFileName(scratch).Substring(6), "N", out var _) && (fullPath == scratch || fullPath.StartsWith(scratch + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)), "Codex could not confirm separate storage. The shared profile was left closed. Try again after the Store update completes.");
		Regular(fullPath, directory: true);
		foreach (string item in Directory.EnumerateFileSystemEntries(fullPath))
		{
			FileAttributes attributes = File.GetAttributes(item);
			bool flag = (attributes & FileAttributes.Directory) != 0;
			if (flag && (attributes & FileAttributes.ReparsePoint) == 0)
			{
				ClearProbe(scratch, item);
			}
			else if (flag)
			{
				Directory.Delete(item, recursive: false);
			}
			else
			{
				File.Delete(item);
			}
		}
		Directory.Delete(fullPath, recursive: false);
	}
}

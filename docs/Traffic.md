# What connects to the internet?

The switcher has no analytics endpoint, automatic report upload or built-in service for downloading updates. It starts programs that can use the network.

## What we measured

On December 26, 2026, we checked two builds of **0.3.0-preview.5** on Windows build 26300. Windows reported **no TCP connections or listeners and no UDP endpoints** for the test processes at the sample times.

**Interrupted launch.** A background test loaded the manager from the build with installer SHA-256 `27b445e77a041f9eefee37d81c974e82f854bff59c09aa2a909e6b55bc2a4c0c`. It checked empty and partial records with simulated process activity for 71 cycles. The observer collected 11 paired readings over 15.83 seconds. The longest gap was 1.51 seconds. This check used the manager's status code without opening a window.

**Native dialogs and offline demos.** We took 51 paired readings during five earlier runs, before the change to interrupted launches. The installer SHA-256 was `1d52b3d08dfa6cf6740bffd9734c4768df310d9cea6f06f75185cb704af88609`. Both demo programs match the later build byte for byte.

| Scenario | Elapsed | Complete TCP/UDP pairs | Longest gap |
| --- | ---: | ---: | ---: |
| Native dialogs, including the reconnect picker and recovery | 22.18 s | 12 | 1.87 s |
| Extracted manager demo | 11.59 s | 5 | 2.11 s |
| Setup demo through repair and uninstall | 28.38 s | 18 | 1.69 s |
| Cancel migration | 5.91 s | 3 | 1.65 s |
| Migrate and restore sample files | 21.21 s | 13 | 1.73 s |

The [observer](../verify/SocketSample.cs) first detected its own TCP listener and UDP socket on loopback in each run. It then queried Windows for endpoints owned by the process hosting the tested code. It recorded counts and timing, without addresses or packet contents. The two queries in a pair run in sequence. Brief connections between readings can go unseen.

All runs used fictional profiles. The five window tests ran on a private desktop. We did not measure a live installer, launching a signed-in profile, a browser handoff, the Store, ChatGPT, Codex or other processes. These checks cannot establish destinations, request counts or bytes transferred. [Repeat the window measurements](Building.md#create-a-local-candidate).

The rest of this guide describes how the switcher works from the source. ChatGPT Desktop, a connected service, a browser or Windows can change independently.

## When you open a profile

The launcher checks the installed Microsoft Store package, reads the chosen profile and starts ChatGPT Desktop with separate storage. Desktop handles the account and its connections to OpenAI and any services you use. The switcher does not act as a proxy for your conversations.

For a compatibility check the launcher runs the installed Codex helper with temporary folders. It exchanges startup messages through local input and output streams. The model address for the check is a loopback address on this PC. The check disables analytics and startup update checks for that helper process. Those settings do not change your normal ChatGPT sessions.

Sources [launcher checks](../src/Launcher.cs#L392-L504) and [Windows account checks](../src/AccountProcesses.cs).

## When a browser returns to the app

1. Your browser and the service handle authorization. If you choose Thread Guard as the Windows handler for Codex links, Windows can pass it the return link.
2. For a supported reconnect, you select the running profile where you started. Thread Guard checks the running process, package and profile folder again. Cancel if you are unsure.
3. The original return link may contain a temporary authorization code. The handler passes it to Desktop as a local process argument. Desktop uses the selected profile folder to route the request. If the original process exits after the last check, Desktop may open a new window for that same profile. Check the connection there before trying again. Treat command-line captures, process logs and screenshots as sensitive.
4. Thread Guard replaces its last status with the time, link category and result. That status omits the URL and authorization code. Forwarding a link does not prove the provider completed the connection.

Thread Guard blocks links to individual threads when it handles them. Supported settings, Dot, automation and plugin links use predefined pages. A tool link may open a details page. The handler does not run the tool. Choosing a different Windows handler changes which links reach Thread Guard.

Sources [Link rules](../src/Links.cs#L35-L85), [profile selection](../src/Dispatch.cs#L30-L48) and [Windows handoff](../src/ThreadGuard.cs#L46-L165).

## Updates and diagnostics

Optional recovery watches Windows package events and can reopen profiles that were running when an update began. For an MSIX installation, Windows first reports a file. The switcher keeps a temporary list of running profiles in memory and waits for a matching completion event and a newer ChatGPT package registered for your Windows account. It saves neither the file path nor the event identifier. Recovery during a real Microsoft Store delivery still needs verification.

**View report** shows six fields. They cover the manager version, Windows version, Desktop package status, Thread Guard, update recovery and the active profile count. **Save report** writes a new text file where you choose. A sync service may upload it if you pick a synced folder. Review the report before sharing.

Sources [Recovery.cs](../src/Recovery.cs#L374-L438), [report fields](../src/Health.cs#L113-L130) and [save dialog](../src/Guide.cs#L195-L230).

## Project website and downloads

A version tag triggers GitHub Actions to upload the unsigned installer and ZIP to a release draft. Actions also stores a build record with the file hashes. A maintainer publishes the tested downloads. GitHub Actions checks the published files against the record. Viewing the repository or downloading an asset contacts GitHub. The installed switcher does not contact GitHub to check for releases. GitHub repository statistics and release download counts measure activity on GitHub. They cannot show who installed the switcher, which profiles are open or which accounts reconnected. The project uses local artwork in its README and no visitor counter.

## What remains after uninstall?

The switcher keeps local profile data, sign-ins and diagnostic files after removal. Someone using your Windows login may be able to open a signed-in profile. Sign out in each profile before removal to end those sessions.

[Data and retention](../PRIVACY.md) · [Private reporting](../SECURITY.md) · [Windows test plan](Acceptance.md)

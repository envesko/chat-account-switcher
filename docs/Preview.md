# Chat Account Switcher manager demo

This Windows demo lets you try separate profiles for ChatGPT Desktop with fictional accounts. It runs offline. It cannot launch ChatGPT, receive a browser link, change Windows startup or install shortcuts. This independent project is unaffiliated with OpenAI.

## Try it

Use Windows x64 with .NET Framework 4.8 and extract the ZIP into a new writable folder. This is an unsigned review build. You can view the sample screens in Gallery.html without running the program.

1. Open **ProfileManagerPreview.exe**. Choose **Import selected** to try Personal and Business, or **Skip** to start with an empty list. You can import skipped samples in Settings.
2. Select **Add profile**. Enter a fictional name such as Studio, pick an icon and color, and choose **Next**. Review the simulated settings and select **Create profile**.
3. Select a profile to mark it as running. Choose **Try reconnecting** and select the sample that started the connection. Only running samples are available. Cancel leaves the connection unassigned.
4. Under **Settings**, open **Setup guide**. Pick a template or try **Connection check**. Review the sample ChatGPT version, compatibility advice and link setting, then select **View report**. All results are simulated.
5. With a sample running, open **Settings** and choose **Preview update recovery**. This walkthrough shows the order that profiles would reopen. No update runs.

## Change or remove a sample

Use the three-dot menu to edit a profile. Choose **Close sample** before archiving or removing a running profile. **Archive** lets you restore it later from the archive icon beside Settings. **Remove from list** keeps the folder. Only the supplied Personal and Business samples can be imported again after removal.

Tab moves between controls. Space activates the focused control. Esc cancels the current dialog. In the reconnect picker, Alt+P and Alt+B select the original Personal and Business samples when available.

## What stays on this computer

The demo stores names, icons, choices and simulated shortcut files in PreviewData beside the program. Running status resets when you exit. Use fictional names. Never enter credentials or paste a connection link into this demo.

For a fresh start, extract another copy into a new folder. To remove the demo, close it and delete only its extracted folder, including PreviewData if you no longer need the sample profiles. No installed ChatGPT profile is part of that folder.

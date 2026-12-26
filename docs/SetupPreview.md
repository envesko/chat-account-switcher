# Chat Account Switcher setup demo

Extract the ZIP to a new, writable folder on Windows x64 with .NET Framework 4.8. Open **Screens.html** for an illustrated guide, or open **ProfileSetupPreview.exe** for the interactive demo.

This unsigned demo uses fictional profiles, placeholder programs and simulated Windows settings. It keeps everything in **MigrationData** and **SetupData** beside the preview. It does not open ChatGPT, access accounts, register apps or change real shortcuts. The Windows installer is a separate build and is excluded from this ZIP.

## Try migration

1. Select **Try migration** on the first screen. The preview creates a sample installation with Personal and Business profiles. Automatic recovery starts on, and the existing Thread Guard registration stays in place.
2. Review the two profiles and choose **Migrate**. Choosing **Cancel** instead leaves the original sample installation intact.
3. Select **Try an upgrade**, then **Upgrade**. The preview carries the migration backup and your choices into a second release.
4. Select **Back to setup**, then **Uninstall...**. Choose **Uninstall** to restore the original programs while keeping the current sample profiles.

## Try a fresh install

Open the preview and choose **Install**. All three options start off. Choose **Back to setup** to try **Repair**, or **Try an upgrade** to simulate a newer version. Under **Uninstall...**, try **Cancel**, then open the confirmation again and choose **Uninstall**. A fresh install has no earlier programs to restore.

The two demos keep their state separately. To revisit migration, select **Try migration** from the fresh install screen. If you already installed the regular sample, uninstall that sample first or extract a new copy of the ZIP. The files inside the sample folders are placeholders. Run only the preview in the top folder.

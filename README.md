# Channels • Quasar - 17.4v — UI demo

Windows Forms mock-up of the supplied classic interface. Local manual inventory only. No remote agent, listening socket, command execution, monitoring or access to other computers. Context menu items with remote-action names open a labeled simulation dialog. The title and status bar identify the demo. Insights contain synthetic data.

## Build online
Upload all files (including hidden `.github` and `tools` folders) to a GitHub repository. Use Actions > Build Windows App > Run workflow. Download Channels-Quasar-Windows-x64 from Artifacts. No local development software required. Standard public-repository runners are free subject to GitHub policy. The EXE is unsigned.

The build retrieves the pinned MIT flag-icons package and uses sharp to create an embedded flat PNG atlas; no emoji glyphs or runtime flag downloads. Missing country codes are blank. If building locally, first run `npm install --no-save --package-lock=false flag-icons@7.5.0 sharp@0.34.5` and `node tools/prepare-flags.cjs`, then run the dotnet publish command in the workflow. The generated atlas and license are not in the source archive; the build creates them.

Manage uses the previous fixed demo credentials (admin / Bradon123), not production authentication. Records remain in local application data. Use Manage to add records, then right-click a row. Main window starts at a compact reference-like size; scroll horizontally or maximize to see the remaining columns. The terminal icon and native Windows title bar remain. Native rendering varies by Windows build, DPI and theme; exact pixel matching has not been verified. No Windows compilation or GUI testing was performed here.

## Local storage and connection dialog update
Records are stored in `%LOCALAPPDATA%\ChannelsQuasar\machines\<hashed Windows machine identity>\devices.json`, separated by Windows computer and user account. An existing previous-version AppData record file is moved to the new folder on first load. Copying the EXE alone does not copy any records. This is local storage isolation, not encryption or tamper-proof authentication. Records survive app restarts, reboot and replacing the EXE, but not necessarily deleting the profile, reinstalling Windows or changing its machine identity. There is no synchronization.

A single left click on a main dashboard device opens a clearly labeled simulated firewall-check dialog. It uses one random four-digit error number per click; Retry reopens the same message with the same number, and OK or closing the dialog dismisses it. It never checks or changes firewall settings or connects to the listed device. Right-click menus and the Manage editor remain available.

## Native dialog update
The main-list simulated firewall error now uses the OS-native Windows TaskDialog with standard OK and Retry buttons, a warning icon, and a random four-digit simulated error code. No firewall setting is checked or modified. Windows compilation and GUI testing remain unverified.

# Windows accessibility checks

## Keyboard use

- Press Tab or Shift+Tab to move between actions. Press Space to change a switch. In an icon or color group, use the arrow keys to change the choice.
- In the profile list, each available profile and its Manage button are separate tab stops. F5 checks the status and keeps focus on the same profile and action when possible. Use Home, End, Page Up and Page Down in long lists.
- When reconnecting, focus starts on Cancel. Tab skips closed profiles. Check the full profile name before confirming. Esc cancels. Any shortcut shown beside a profile applies to that profile only.
- During profile creation, Back returns to the editor and Esc cancels setup. For a removable profile, the confirmation opens with Cancel selected.

## Evidence from the offscreen review

The desktop checks used generated profiles and WinForms controls hosted as child windows. They did not send input to other applications or change the Windows theme.

| Area | Reproduced before the change | Regression check |
| --- | --- | --- |
| Profile editor | Tab moved from the name directly to Next. The field exposed no description for a rejected name. | Traverse the icon and color choices before Next. Confirm the field describes a duplicate name and clears the message when edited. |
| Manager | F5 moved focus from the selected profile to the list container. | Refresh both a profile and its Manage action and check the active destination. |
| Reconnect | In high contrast, End left the last profile offscreen. | Use End and Home with the Windows scrollbar. Tab past a closed profile without sending a link. |
| Primary buttons | A light hover sample measured 3.93 to 1. The previous dark focus outline was nearly the same color as its background. | Check rendered label contrast at rest and on hover in both themes. The focused primary button now uses its text color for the outline. |

The [manager tests](../tests/ManagerTests.cs) also exercise light, dark and system-color layouts at four display scales and two text sizes. The [setup checks](../verify/SetupTests.cs) cover three scales and two text sizes. The [private desktop check](../verify/WindowCheck.cs) inspects native dialog descriptions and control names. See [Building](Building.md) to run these checks.

## Keyboard and Windows accessibility results

On December 26, 2026, the [private desktop test](../verify/DesktopAccess.cs) ran 35 checks against the native preview.5 windows on Windows build 26300. All 35 passed. This [earlier build](Acceptance.md#earlier-offline-checks) preceded the fix for incomplete process records. The test used fictional profiles, the app's system-color mode, a 125% layout scale and 120% text. It read names, descriptions and disabled states through Microsoft Active Accessibility. It sent keys directly to the test controls.

- The guide identified both existing profiles as unavailable and focused **Use another name**.
- Tab reached the name, icon, accent color, Next and Cancel. The Right Arrow key selected the next icon. The name field exposed a duplicate-name error and cleared it on edit.
- The reconnect picker opened on Cancel. Tab reached the running profile and skipped the closed one. No profile was selected. When both were closed, the picker exposed instructions and focused Close.
- The recovery window identified which profile it was checking, which needed attention and which it skipped. Its final action changed from Stop recovery to Close.

The [setup demo](../verify/SetupFlow.cs) also exposed page descriptions and names for its buttons and options through the Windows interface during install, repair, removal, migration and cancellation. These checks read the information available to a screen reader. They do not establish what a person hears.

## Still requires a Windows test account

1. Use Narrator with the keyboard alone. Check that the guide announces existing profiles, name errors, status changes and the destination for a reconnect. Verify the actions and focus order on installer failure, recovery, removal and cancellation.
2. Test both dark and light Windows contrast themes. Check the foreground, background, selected icon, toggle position, status label, hover and focus outline. Move focus through an overflowing list with unavailable destinations.
3. Move between displays at different scales. Increase the Windows text size and use a small laptop screen. Check long profile names, menu placement, report values and whether every action remains reachable.
4. Record the installer checksum, Windows build, display settings and result for each scenario in the [acceptance matrix](Acceptance.md). Use fictional profiles and omit sign-in details and return links.

The sampled colors and simulated scales cover specific regressions. A screen reader run, live contrast themes and mixed-display behavior still need individual verification.

# Changelog

## 1.0.2

### Windows
- New device alerts now show as Windows notifications, and keep working while the app is minimized. Clicking one brings the app back.
- Tab stops once on each list row, and the search box comes before the device list.

### Devices
- Scans cover the whole network on subnets larger than /24 (up to /22), so devices outside your own /24 are found.
- Devices are listed in full address order across subnets.
- Mark all as known asks for a second tap first.
- Background checks get more time to finish on large networks.

### Home and Wi-Fi
- Ping router starts pinging straight away.
- All networks shows the same security name as the network details.

### Android
- The status bar is dimmed behind confirmation dialogs.

## 1.0.1

### Windows
- The window no longer opens partly off screen when a second monitor is connected. Size, position and the maximized state are restored on the display the window was closed on, and kept inside it.
- The navigation rail stays visible at every window width, including on pages opened from a tab.
- Page content lines up with the rail instead of floating in the middle of wide windows.
- Keyboard: Tab reaches every tappable item, and Enter or Space opens it.

### Devices
- One scan finds every device, and known devices are no longer added again as new ones.
- Devices that come back on a new address are recognised, and "Seen before on another address?" lets you merge them yourself.
- The 2.4 GHz and 5 GHz networks of the same router can be linked, so their devices are shared.
- Device names are saved reliably, even when you switch to another device straight away.
- Forget now works: select it twice to confirm.

### Tools and Wi-Fi
- DNS lookup with no server set now tries each of the network's DNS servers, so one dead server no longer fails the lookup.
- The Channels chart shows one name per channel ("Name +3") instead of stacking names over the curves.
- Subnet calculator shows the copy hint, and copy messages keep acronyms like IP and DNS in capitals.

### Android
- The status and navigation bars match the app's theme on Android 14 and earlier.
- The Permissions screen shows nearby Wi-Fi access as allowed as soon as it is granted.
- The background location explanation uses the app's own dialog.

### Everywhere
- Home shows a banner when a newer version is available in the store.
- Android now needs version 6.0 (API 23) or later.

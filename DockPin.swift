import AppKit

// Replace the tile identity so the Dock can build a new image for this
// bundle while keeping the app in the same slot.
func refreshDockPin(_ app: URL, custom: Bool) throws {
    let domain = "com.apple.dock" as CFString
    let key = "persistent-apps" as CFString
    CFPreferencesAppSynchronize(domain)
    guard var tiles = CFPreferencesCopyAppValue(key, domain) as? [[String: Any]] else { return }
    var changed = false
    var assigned = Set(tiles.compactMap { ($0["GUID"] as? NSNumber)?.uint32Value })
    for index in tiles.indices {
        guard var tile = tiles[index]["tile-data"] as? [String: Any],
              tile["bundle-identifier"] as? String == "local.dualcodex.side",
              let file = tile["file-data"] as? [String: Any],
              let path = file["_CFURLString"] as? String,
              URL(string: path)?.standardizedFileURL.path == app.standardizedFileURL.path else { continue }
        tile["dock-extra"] = !custom
        tile["book"] = try app.bookmarkData(options: .minimalBookmark, includingResourceValuesForKeys: nil, relativeTo: nil)
        tile.removeValue(forKey: "file-mod-date")
        tile.removeValue(forKey: "parent-mod-date")
        var guid = UInt32.random(in: 1...UInt32.max)
        while assigned.contains(guid) {
            guid = UInt32.random(in: 1...UInt32.max)
        }
        assigned.insert(guid)
        tiles[index]["GUID"] = NSNumber(value: guid)
        tiles[index]["tile-data"] = tile
        changed = true
    }
    guard changed else { return }
    CFPreferencesSetAppValue(key, tiles as CFArray, domain)
    guard CFPreferencesAppSynchronize(domain) else {
        throw InstallError("图标已经写入，但无法刷新 Dock 固定项。")
    }
    let dockID = "com.apple.dock"
    let docks = NSRunningApplication.runningApplications(withBundleIdentifier: dockID)
    guard !docks.isEmpty else { return }
    let oldPIDs = Set(docks.map(\.processIdentifier))
    for dock in docks where !dock.isTerminated {
        guard dock.terminate() else {
            throw InstallError("图标已写入，但 macOS 未允许刷新 Dock。")
        }
    }
    // Let the new Dock read the tile before relaunching the app.
    let deadline = ProcessInfo.processInfo.systemUptime + 5
    repeat {
        if NSRunningApplication.runningApplications(withBundleIdentifier: dockID)
            .contains(where: { !$0.isTerminated && !oldPIDs.contains($0.processIdentifier) }) {
            return
        }
        Thread.sleep(forTimeInterval: 0.1)
    } while ProcessInfo.processInfo.systemUptime < deadline
    throw InstallError("图标已写入，但等待 Dock 重新打开超时。")
}

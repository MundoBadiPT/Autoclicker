import AppKit
import Combine
import SwiftUI

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let model = AppModel()
    private var window: NSWindow!
    private var practice: PracticeWindow?
    private var statusItem: NSStatusItem?
    private var watching: Set<AnyCancellable> = []

    func applicationDidFinishLaunching(_ note: Notification) {
        NSApp.mainMenu = mainMenu()
        makeWindow()
        makeStatusItem()
        NSApp.activate(ignoringOtherApps: true)
        model.checkForUpdate()
        // Long runs: macOS slows down apps it thinks are idle, and puts the Mac to sleep.
        model.runner.$state.map { $0 != .idle }.removeDuplicates().sink { [weak self] on in self?.keepAwake(on) }.store(in: &watching)
    }

    private var awake: NSObjectProtocol?
    private func keepAwake(_ on: Bool) {
        if let awake { ProcessInfo.processInfo.endActivity(awake) }
        awake = on ? ProcessInfo.processInfo.beginActivity(options: [.userInitiated, .latencyCritical, .idleDisplaySleepDisabled], reason: "Clicking") : nil
        let icon = NSImage(systemSymbolName: on ? "cursorarrow.click.2" : "cursorarrow.rays", accessibilityDescription: "Autoclicker")
        icon?.isTemplate = true
        statusItem?.button?.image = icon
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool { showWindow(); return true }
    func applicationWillTerminate(_ note: Notification) {
        model.runner.stop()
        model.save()
    }

    private func makeWindow() {
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 860, height: 640),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        window.title = "Autoclicker"
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.isReleasedWhenClosed = false
        window.contentMinSize = NSSize(width: 760, height: 520)
        window.level = model.set.onTop ? .floating : .normal
        window.contentView = NSHostingView(rootView: MainView(openPractice: { [weak self] in self?.openPractice() }).environmentObject(model).environmentObject(model.runner))
        window.center()
        window.setFrameAutosaveName("main")
        model.window = window
        window.makeKeyAndOrderFront(nil)
    }

    @objc private func showWindow() {
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    @objc private func openPractice() {
        practice?.close()
        practice = PracticeWindow(model.pal)
        practice?.makeKeyAndOrderFront(nil)
    }

    // MARK: The menu bar

    private func makeStatusItem() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let menu = NSMenu()
        menu.delegate = self
        item.menu = menu
        statusItem = item
        keepAwake(false)
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        func add(_ title: String, _ what: Selector) { menu.addItem(withTitle: title, action: what, keyEquivalent: "").target = self }
        add((model.runner.isIdle ? "Start" : "Stop") + " (\(model.set.startKey.text))", #selector(startOrStop))
        if model.runner.state == .running { add("Pause (\(model.set.pauseKey.text))", #selector(pause)) }
        if model.runner.state == .paused { add("Resume (\(model.set.pauseKey.text))", #selector(pause)) }
        menu.addItem(.separator())
        add("Open Autoclicker", #selector(showWindow))
        add("Quit", #selector(quit))
    }

    @objc private func startOrStop() { model.startOrStop() }
    @objc private func pause() { model.runner.togglePause() }
    @objc private func quit() { NSApp.terminate(nil) }

    private func mainMenu() -> NSMenu {
        let bar = NSMenu()
        func menu(_ title: String, _ items: [NSMenuItem]) {
            let m = NSMenu(title: title), top = NSMenuItem()
            items.forEach(m.addItem)
            top.submenu = m
            bar.addItem(top)
        }
        func item(_ t: String, _ s: Selector, _ k: String, _ mods: NSEvent.ModifierFlags = .command) -> NSMenuItem {
            let i = NSMenuItem(title: t, action: s, keyEquivalent: k)
            i.keyEquivalentModifierMask = mods
            return i
        }
        menu("Autoclicker", [
            item("About Autoclicker", #selector(NSApplication.orderFrontStandardAboutPanel(_:)), "", []), .separator(),
            item("Hide Autoclicker", #selector(NSApplication.hide(_:)), "h"),
            item("Hide Others", #selector(NSApplication.hideOtherApplications(_:)), "h", [.command, .option]), .separator(),
            item("Quit Autoclicker", #selector(NSApplication.terminate(_:)), "q")])
        // Without an Edit menu, copy and paste don't work in text fields.
        menu("Edit", [
            item("Undo", Selector(("undo:")), "z"), item("Redo", Selector(("redo:")), "z", [.command, .shift]), .separator(),
            item("Cut", #selector(NSText.cut(_:)), "x"), item("Copy", #selector(NSText.copy(_:)), "c"),
            item("Paste", #selector(NSText.paste(_:)), "v"), item("Select All", #selector(NSText.selectAll(_:)), "a")])
        let practice = item("Practice Pad", #selector(openPractice), "p")
        practice.target = self
        menu("Window", [
            item("Close", #selector(NSWindow.performClose(_:)), "w"), item("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m"),
            .separator(), practice])
        return bar
    }
}

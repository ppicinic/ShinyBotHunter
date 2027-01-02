// Required into the dashboard's main process before the dashboard's own code, so no window can be shown before this runs.
// A window on the primary monitor goes to the emulators' monitor, or to any other one when the emulators are on the primary.
const { app, BrowserWindow, screen } = require('electron')
const fs = require('fs')

Object.defineProperty(BrowserWindow.prototype, 'show', {
  value() {
    const primary = screen.getPrimaryDisplay()
    const emulators = screen.getDisplayNearestPoint({ x: Number(app.commandLine.getSwitchValue('qa-emulator-x')), y: 0 })
    const target = emulators.id !== primary.id ? emulators : screen.getAllDisplays().find((d) => d.id !== primary.id) ?? primary
    const bounds = this.getBounds()
    if (target.id !== primary.id && screen.getDisplayMatching(bounds).id === primary.id) {
      const [from, to] = [primary.workArea, target.workArea]
      this.setBounds({
        ...bounds,
        x: to.x + Math.max(0, Math.min(bounds.x - from.x, to.width - bounds.width)),
        y: to.y + Math.max(0, Math.min(bounds.y - from.y, to.height - bounds.height))
      })
    }
    this.showInactive()
    const shown = screen.getDisplayMatching(this.getBounds())
    fs.appendFileSync(app.commandLine.getSwitchValue('qa-steps-log'),
      `${new Date().toISOString()} window "${this.getTitle()}" shown at ${JSON.stringify(this.getBounds())} on display ${shown.id} (${shown.id === primary.id ? 'primary' : 'not primary'})\n`)
  }
})

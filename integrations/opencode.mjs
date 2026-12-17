import { Plugin } from "@opencode/plugin"
import { spawn } from "node:child_process"

const executable = "__PEEK_EXE__"
const states = new Map([
  ["session.execution.started", "Pracuje"],
  ["session.execution.succeeded", "Idle"],
  ["session.execution.failed", "Błąd"],
  ["session.execution.interrupted", "Idle"],
  ["session.archived", "remove"],
  ["session.deleted", "remove"]
])

// Keep execution order. Never pass an event object, prompt, or provider configuration.
let tail = Promise.resolve()
function emit(message) {
  if (!message.sessionID) return
  tail = tail.then(() => new Promise(resolve => {
    const child = spawn(executable, ["hook", "opencode"], {
      windowsHide: true, stdio: ["pipe", "ignore", "ignore"], timeout: 2500
    })
    child.on("error", resolve)
    child.on("exit", resolve)
    child.stdin.on("error", () => {})
    child.stdin.end(JSON.stringify(message))
  })).catch(() => {})
}

export default Plugin.define({
  id: "uasgepeek",
  async setup(ctx) {
    const controller = new AbortController()
    await ctx.session.hook("context", ({ sessionID, model, options }) => {
      emit({ sessionID, directory: ctx.location.directory, modelID: model.id, providerID: model.providerID,
        reasoningEffort: options.reasoningEffort, state: "Pracuje" })
    })
    const types = [...states.keys(), "session.model.selected"]
    async function listen() {
      for await (const event of ctx.event.subscribe({ types, signal: controller.signal })) {
        const d = event.data
        const sessionID = d?.sessionID ?? event.durable?.sessionID ?? d?.session?.id
        if (!sessionID) continue
        const message = { sessionID, directory: d?.directory ?? event.location?.directory,
          state: states.get(event.type) }
        if (event.type === "session.model.selected") {
          message.modelID = d?.model?.id ?? d?.modelID ?? null
          message.providerID = d?.model?.providerID ?? d?.providerID
        }
        emit(message)
      }
    }
    void listen().catch(() => {})
    return () => controller.abort()
  }
})

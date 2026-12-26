package io.github.pedropasinn.mobilepad.input

import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import io.github.pedropasinn.mobilepad.lab.LabProbe
import io.github.pedropasinn.mobilepad.lab.LabStage
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.StateStream

/**
 * Collects input from on-screen controls, a physical controller and motion (tilt steering,
 * shake), and merges them. Motion updates come from the sensor thread.
 */
class GamepadInput {
    private val touch = MutableStateFlow(ControllerState.NEUTRAL)
    private val physical = MutableStateFlow(ControllerState.NEUTRAL)
    private val motion = MutableStateFlow(ControllerState.NEUTRAL)
    private val _merged = MutableStateFlow(ControllerState.NEUTRAL)
    val state: StateFlow<ControllerState> = _merged.asStateFlow()

    private val stream = StateStream()

    /** Every state on its way to the game, for one collector: unlike [state], a press that ended while it was busy is not skipped. */
    val states: Flow<ControllerState> = stream.states

    /**
     * Outputs held by a named control (a custom button, a latched accelerator), each owner on its
     * own: releasing one control never lets go of a button another one still holds. Without this, a
     * tap on the face button A released the latched "gas" custom button that also sends A.
     */
    private val holds = LinkedHashMap<String, Hold>()

    private data class Hold(val mask: Int, val leftTrigger: Boolean, val rightTrigger: Boolean)

    private val _resets = MutableStateFlow(0)

    /**
     * Counts [releaseAll] calls (the app left the foreground): controls that keep their own pressed
     * look (a latched button's lit ring) clear it when this changes.
     */
    val resets: StateFlow<Int> = _resets.asStateFlow()

    /** Physical-controller state only, used for gestures such as waking the screen. */
    val physicalState: StateFlow<ControllerState> = physical.asStateFlow()

    fun touch(transform: (ControllerState) -> ControllerState) {
        touch.update(transform)
        publish()
    }

    fun physical(transform: (ControllerState) -> ControllerState) {
        physical.update(transform)
        publish()
    }

    fun motion(transform: (ControllerState) -> ControllerState) {
        motion.update(transform)
        publish()
    }

    /** Button remapping: source button mask to target mask (0: disabled). Touch and physical input both go through it. */
    @Volatile
    var remap: Map<Int, Int> = emptyMap()
        set(value) { field = value; publish() }

    /** On-screen buttons currently held. */
    fun touchHeld(): Boolean = touch.value.buttons != 0 || touch.value.leftTrigger > 0 || touch.value.rightTrigger > 0 ||
        synchronized(this) { holds.isNotEmpty() }

    fun resetTouch() {
        touch.value = ControllerState.NEUTRAL
        publish()
    }

    /** [owner] holds ([down]) or lets go of [mask] and/or a whole trigger. */
    fun hold(owner: String, mask: Int, leftTrigger: Boolean = false, rightTrigger: Boolean = false, down: Boolean) {
        synchronized(this) {
            if (down) holds[owner] = Hold(mask, leftTrigger, rightTrigger) else holds.remove(owner)
        }
        publish()
    }

    /** Whether [owner] currently holds its output (a latched button keeps holding across rotations). */
    @Synchronized
    fun isHeld(owner: String): Boolean = owner in holds

    /**
     * Lets go of everything: touch, holds and the physical controller. Called when the app leaves the
     * foreground: the releases that follow (finger up, controller key up) never reach a paused activity.
     */
    fun releaseAll() {
        synchronized(this) { holds.clear() }
        touch.value = ControllerState.NEUTRAL
        physical.value = ControllerState.NEUTRAL
        _resets.update { it + 1 }
        publish()
    }

    @Synchronized
    private fun publish() {
        var touched = touch.value
        for (h in holds.values) {
            touched = touched.copy(
                buttons = touched.buttons or h.mask,
                leftTrigger = if (h.leftTrigger) 255 else touched.leftTrigger,
                rightTrigger = if (h.rightTrigger) 255 else touched.rightTrigger,
            )
        }
        val merged = ControllerState.merge(ControllerState.merge(touched, physical.value), motion.value)
        val out = if (remap.isEmpty()) merged else merged.copy(buttons = remapButtons(merged.buttons, remap))
        _merged.value = out
        stream.offer(out)
        // Lab stage `state` (labs/SPEC.md §3); off outside a lab run.
        if (LabProbe.enabled) LabProbe.record(LabStage.STATE, out)
    }
}

/** Applies [remap] to a button mask: remapped sources are cleared, then each pressed source sets its target. */
fun remapButtons(buttons: Int, remap: Map<Int, Int>): Int {
    var out = buttons
    for (src in remap.keys) out = out and src.inv()
    for ((src, dst) in remap) if (buttons and src != 0) out = out or dst
    return out
}

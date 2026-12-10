package io.github.pedropasinn.mobilepad.ui

import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min

/**
 * Compares the two landscape proposals of docs/design/CONTROLE.md on the Galaxy S25 (891 × 411 dp)
 * with numbers taken from [PadGeometry], the same boxes the controller draws:
 *
 * - reach: distance from the lower corner of the thumb's side (where the thumb's base rests in a
 *   landscape grip) to the centre of each control, in mm. A model, not a measurement of hands.
 * - target: the smallest side of what one fingertip presses (one face button, one D-pad arm), in mm.
 * - gaps: the closest two separate controls come, in mm (multitouch: two thumbs, no shared edge).
 * - free: the largest empty rectangle between the controls, for the reconnection veil's text or a
 *   second screen.
 *
 * Proposal A is the built-in layout (with the status chip); B is [LayoutPreset.MONITOR]. The report
 * goes to build/ergonomia.json; the test fails if B loses what it was chosen for.
 */
class ErgonomiaTest {
    private val w = 891f
    private val h = 411f
    private fun mm(dp: Float) = dp * 25.4f / 160f

    /** What one fingertip presses inside each part, at scale 1 (dp). */
    private fun pressSize(key: String, b: PartBox, scale: Float): Float = when (key) {
        PadPart.FACE, PadPart.DPAD -> b.w / 3f
        PadPart.SYSTEM -> 32f * scale
        else -> min(b.w, b.h)
    }

    private val controls = listOf(
        PadPart.LT, PadPart.LB, PadPart.RB, PadPart.RT, PadPart.LSTICK, PadPart.DPAD, PadPart.L3,
        PadPart.FACE, PadPart.RSTICK, PadPart.R3, PadPart.SYSTEM,
    )

    private class Report(
        val reach: Map<String, Float>, val target: Map<String, Float>,
        val minGap: Float, val minGapPair: String, val free: PartBox,
    )

    private fun evaluate(layout: PadLayout): Report {
        val placed = PadGeometry.placed(layout, w, h, false).filterKeys { it in controls }
        val reach = placed.mapValues { (_, b) ->
            val px = if (b.cx < w / 2) 0f else w
            mm(hypot(b.cx - px, b.cy - h))
        }
        val target = placed.mapValues { (k, b) -> mm(pressSize(k, b, layout[k].scale)) }
        var gap = Float.MAX_VALUE
        var pair = ""
        val list = placed.entries.toList()
        for (i in list.indices) for (j in i + 1 until list.size) {
            val a = list[i].value
            val c = list[j].value
            val dx = max(0f, max(a.x - c.right, c.x - a.right))
            val dy = max(0f, max(a.y - c.bottom, c.y - a.bottom))
            val d = hypot(dx, dy)
            if (d < gap) { gap = d; pair = "${list[i].key}–${list[j].key}" }
        }
        return Report(reach, target, mm(gap), pair, largestFree(placed.values.toList()))
    }

    /** Largest empty rectangle on a 4 dp grid, 6 dp clear of every control and of the edges. */
    private fun largestFree(boxes: List<PartBox>): PartBox {
        val step = 4f
        val cols = (w / step).toInt()
        val rows = (h / step).toInt()
        val busy = Array(rows) { r -> BooleanArray(cols) { c ->
            val x = c * step + step / 2
            val y = r * step + step / 2
            x < 6f || y < 6f || x > w - 6f || y > h - 6f ||
                boxes.any { x > it.x - 6f && x < it.right + 6f && y > it.y - 6f && y < it.bottom + 6f }
        } }
        // Largest rectangle in a histogram, row by row.
        val heights = IntArray(cols)
        var best = PartBox(0f, 0f, 0f, 0f)
        for (r in 0 until rows) {
            for (c in 0 until cols) heights[c] = if (busy[r][c]) 0 else heights[c] + 1
            for (c in 0 until cols) {
                var hmin = Int.MAX_VALUE
                for (e in c until cols) {
                    hmin = min(hmin, heights[e])
                    if (hmin == 0) break
                    val area = (e - c + 1) * hmin
                    if (area * step * step > best.w * best.h) {
                        best = PartBox(c * step, (r - hmin + 1) * step, (e - c + 1) * step, hmin * step)
                    }
                }
            }
        }
        return best
    }

    private fun json(name: String, r: Report): String {
        fun m(v: Map<String, Float>) = v.entries.joinToString(",", "{", "}") { "\"${it.key}\":${"%.1f".format(it.value)}" }
        val f = r.free
        return """"$name":{"alcance_mm":${m(r.reach)},"alvo_mm":${m(r.target)},"menor_folga_mm":${"%.1f".format(r.minGap)},""" +
            """"menor_folga_entre":"${r.minGapPair}","livre_dp":{"x":${f.x},"y":${f.y},"w":${f.w},"h":${f.h}},""" +
            """"livre_pct":${"%.1f".format(f.w * f.h / (w * h) * 100)}}"""
    }

    @Test
    fun proposalBIsChosenForReachTargetsAndRoom() {
        val a = evaluate(PadLayout())
        val b = evaluate(LayoutPreset.MONITOR.build(w, h, false))
        File("build").mkdirs()
        File("build/ergonomia.json").writeText("{\"tela_dp\":\"${w.toInt()}x${h.toInt()}\"," + json("A", a) + "," + json("B", b) + "}\n")

        val main = listOf(PadPart.LSTICK, PadPart.FACE, PadPart.DPAD, PadPart.RSTICK)
        // Every main control inside the comfortable band of the thumb (20–50 mm from its corner).
        for (k in main) assertTrue("B: $k at ${b.reach[k]} mm", b.reach.getValue(k) in 20f..50f)
        // A fingertip (about 9 mm) on the shoulders and clicks; a face button or D-pad arm as large
        // as A's (the thumb rolls between those); the system buttons are rarely pressed.
        for (k in controls - PadPart.SYSTEM - PadPart.FACE - PadPart.DPAD) assertTrue("B: $k only ${b.target[k]} mm", b.target.getValue(k) >= 9f)
        for (k in listOf(PadPart.FACE, PadPart.DPAD)) assertTrue("B: $k ${b.target[k]} < A", b.target.getValue(k) >= a.target.getValue(k) - 0.05f)
        // No two controls share an edge: two thumbs on two controls never touch the wrong one.
        assertTrue("B: ${b.minGapPair} ${b.minGap} mm apart", b.minGap >= 1.5f)
        // Room in the middle for the veil's two lines (and no smaller than A's).
        assertTrue("B free ${b.free}", b.free.w >= 200f && b.free.h >= 70f)
        assertTrue(b.free.w * b.free.h >= a.free.w * a.free.h)
        // The stick clicks are where A falls short.
        assertTrue(a.target.getValue(PadPart.L3) < 9f && b.target.getValue(PadPart.L3) >= 9f)
    }
}

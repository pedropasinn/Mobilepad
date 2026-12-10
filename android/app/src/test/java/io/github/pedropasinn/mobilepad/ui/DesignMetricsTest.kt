package io.github.pedropasinn.mobilepad.ui

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.compositeOver
import androidx.compose.ui.graphics.luminance
import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min

/**
 * The two proposals of docs/design/README.md measured on the real geometry ([PadGeometry] and the
 * presets), for a Galaxy S25 held in landscape while the player looks at the monitor:
 *
 * - A, "Polegares": [LayoutPreset.MONITOR] + [ConnectionBanner] (panel in the middle, vibration).
 * - B, "Faixa": [LayoutPreset.COMPACT] + an always-on status strip ([StatusPill] under MENU).
 *
 * Writes app/build/design/metricas.json; the assertions hold the chosen proposal to its numbers.
 */
class DesignMetricsTest {
    /** Galaxy S25: 2340 × 1080 px, 6.2" (≈416 px/in), density 2.8125 → 832 × 384 dp, 1 dp ≈ 0.1717 mm. */
    private val mmPerDp = 2.8125f / 416f * 25.4f

    /** Without and with the hole-punch cutout taken off the long side (≈ 30 dp). */
    private val screens = listOf(832f to 384f, 802f to 384f)

    /** Thumb pivots at the bottom corners; comfortable band 25–65 mm from them (adult thumb). */
    private val reachMin = 25f
    private val reachMax = 65f

    private val left = setOf(PadPart.LT, PadPart.LB, PadPart.LSTICK, PadPart.DPAD, PadPart.L3)
    private val right = setOf(PadPart.RT, PadPart.RB, PadPart.RSTICK, PadPart.FACE, PadPart.R3)

    /** Pairs pressed at the same time in play: the gap between them is what keeps a slide off the neighbour. */
    private val together = listOf(
        PadPart.LSTICK to PadPart.LB, PadPart.LSTICK to PadPart.DPAD, PadPart.FACE to PadPart.RB,
        PadPart.FACE to PadPart.RSTICK, PadPart.LSTICK to PadPart.L3, PadPart.FACE to PadPart.R3,
    )

    private fun mm(dp: Float) = dp * mmPerDp

    /** Smallest thing a finger must hit in each part, in dp. */
    private fun target(key: String, b: PartBox) = when (key) {
        PadPart.FACE, PadPart.DPAD -> b.w / 3 // one button / one arm of the cross
        else -> min(b.w, b.h)
    }

    private fun gap(a: PartBox, b: PartBox): Float {
        val dx = max(0f, max(a.x - b.right, b.x - a.right))
        val dy = max(0f, max(a.y - b.bottom, b.y - a.bottom))
        return hypot(dx, dy)
    }

    /** Largest empty rectangle under the top row (y ≥ [top]), on a 4 dp grid; and the largest 4:3 one. */
    private fun freeSpace(parts: Collection<PartBox>, w: Float, h: Float, top: Float): Pair<Float, Float> {
        val step = 4f
        val cols = (w / step).toInt()
        val rows = (h / step).toInt()
        val free = Array(rows) { r -> BooleanArray(cols) { c ->
            val x = c * step + step / 2; val y = r * step + step / 2
            y >= top && parts.none { x >= it.x && x <= it.right && y >= it.y && y <= it.bottom }
        } }
        var best = 0f
        var best43 = 0f
        val heights = IntArray(cols)
        for (r in 0 until rows) {
            for (c in 0 until cols) heights[c] = if (free[r][c]) heights[c] + 1 else 0
            for (c in 0 until cols) {
                var hmin = Int.MAX_VALUE
                for (c2 in c until cols) {
                    hmin = min(hmin, heights[c2]); if (hmin == 0) break
                    val rw = (c2 - c + 1) * step; val rh = hmin * step
                    best = max(best, rw * rh)
                    val fit = min(rw, rh * 4f / 3f)
                    best43 = max(best43, fit * fit * 3f / 4f)
                }
            }
        }
        return best / (w * h) to best43 / (w * h)
    }

    private fun contrast(fg: Color, bg: Color): Float {
        val a = fg.compositeOver(bg).luminance() + 0.05f
        val b = bg.luminance() + 0.05f
        return max(a, b) / min(a, b)
    }

    /** Worst contrast of the reconnection message over every built-in skin. */
    private fun worstContrast(text: Color, plate: Color) = Skins.values.minOf { s ->
        min(contrast(text, plate.compositeOver(s.shellTop)), contrast(text, plate.compositeOver(s.shellBottom)))
    }

    private fun measure(name: String, layout: (Float, Float) -> PadLayout): JSONObject {
        val out = JSONObject().put("proposta", name)
        val perScreen = JSONArray()
        for ((w, h) in screens) {
            val placed = PadGeometry.placed(layout(w, h), w, h, false)
            val reach = placed.filterKeys { it in left || it in right }.mapValues { (k, b) ->
                mm(if (k in left) hypot(b.cx, h - b.cy) else hypot(w - b.cx, h - b.cy))
            }
            val inBand = reach.count { it.value in reachMin..reachMax }
            val targets = placed.filterKeys { it in left || it in right }.mapValues { (k, b) -> mm(target(k, b)) }
            val gaps = together.mapNotNull { (a, b) -> if (a in placed && b in placed) "$a-$b" to mm(gap(placed.getValue(a), placed.getValue(b))) else null }
            val top = placed.filterKeys { it in setOf(PadPart.MENU, PadPart.SYSTEM) }.values.maxOfOrNull { it.bottom } ?: 0f
            val (freeAny, free43) = freeSpace(placed.values, w, h, top)
            perScreen.put(JSONObject()
                .put("tela_dp", "${w.toInt()}x${h.toInt()}")
                .put("alcance_mm", JSONObject(reach.mapValues { "%.1f".format(it.value).toDouble() }))
                .put("no_alcance_confortavel", "$inBand/${reach.size}")
                .put("alcance_max_mm", "%.1f".format(reach.values.max()).toDouble())
                .put("alvo_min_mm", "%.1f".format(targets.values.min()).toDouble())
                .put("alvo_min_parte", targets.minBy { it.value }.key)
                .put("botao_face_mm", "%.1f".format(targets.getValue(PadPart.FACE)).toDouble())
                .put("folga_multitoque_min_mm", "%.1f".format(gaps.minOf { it.second }).toDouble())
                .put("folgas_mm", JSONObject(gaps.associate { it.first to "%.1f".format(it.second).toDouble() }))
                .put("espaco_livre_centro_pct", "%.1f".format(freeAny * 100).toDouble())
                .put("espaco_livre_4x3_pct", "%.1f".format(free43 * 100).toDouble()))
        }
        return out.put("telas", perScreen)
    }

    @Test
    fun compareProposals() {
        val a = measure("A · Polegares (MONITOR + painel e vibração)") { w, h -> LayoutPreset.MONITOR.build(w, h, false) }
            .put("contraste_aviso_pior_skin", "%.1f".format(worstContrast(Color.White, BannerPlate)).toDouble())
            .put("contraste_icone_pior_skin", "%.1f".format(worstContrast(Warning, BannerPlate)).toDouble())
            .put("aviso_sem_olhar", "vibração na queda e na volta")
            .put("texto_aviso_sp", 18)
        val b = measure("B · Faixa (COMPACT + pílula de estado)") { w, h -> LayoutPreset.COMPACT.build(w, h, false) }
            .put("contraste_aviso_pior_skin", "%.1f".format(worstContrast(DarkPalette.text, DarkPalette.surface)).toDouble())
            .put("contraste_icone_pior_skin", "%.1f".format(worstContrast(Warning, DarkPalette.surface)).toDouble())
            .put("aviso_sem_olhar", "nenhum")
            .put("texto_aviso_sp", 13)
        val ref = measure("Referência · layout padrão atual") { _, _ -> PadLayout() }
        val all = JSONObject().put("modelo", JSONObject()
            .put("aparelho", "Galaxy S25 em paisagem, 2340x1080 px, densidade 2,8125, 1 dp = %.4f mm".format(mmPerDp))
            .put("polegar", "pivô no canto inferior de cada lado; faixa confortável $reachMin–$reachMax mm")
            .put("alvo_minimo_recomendado_mm", 9.0)
            .put("contraste_minimo_wcag_aa", 4.5))
            .put("A", a).put("B", b).put("referencia", ref)
        File("build/design").mkdirs()
        File("build/design/metricas.json").writeText(all.toString(1))
        println(all.toString(1))

        // The chosen proposal keeps its promises on both screens.
        for (i in 0 until a.getJSONArray("telas").length()) {
            val t = a.getJSONArray("telas").getJSONObject(i)
            assertTrue("A: alvo mínimo ${t["alvo_min_mm"]} mm", t.getDouble("alvo_min_mm") >= 7.0)
            assertTrue("A: botão de face ${t["botao_face_mm"]} mm", t.getDouble("botao_face_mm") >= 9.0)
            assertTrue("A: folga ${t["folga_multitoque_min_mm"]} mm", t.getDouble("folga_multitoque_min_mm") >= 1.5)
            assertTrue("A: alcance máximo ${t["alcance_max_mm"]} mm", t.getDouble("alcance_max_mm") <= reachMax + 1)
        }
        assertTrue(a.getDouble("contraste_aviso_pior_skin") >= 4.5)
    }
}

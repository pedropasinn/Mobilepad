package io.github.pedropasinn.mobilepad.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Build
import android.widget.Toast
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.Computer
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.DesktopWindows
import androidx.compose.material.icons.rounded.LaptopMac
import androidx.compose.material.icons.rounded.Share
import androidx.compose.material.icons.rounded.SportsEsports
import androidx.compose.material.icons.rounded.Terminal
import androidx.compose.material.icons.rounded.Tv
import androidx.compose.material.icons.rounded.Usb
import androidx.compose.material.icons.rounded.Wifi
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.str

/** Where the guide opens: the welcome of the first launch, or straight at the choice of device. */
enum class GuideStart { WELCOME, HOSTS }

private const val PAGE_WELCOME = 0
private const val PAGE_HOSTS = 1
private const val PAGE_STEPS = 2

private val GuideHost.icon: ImageVector
    get() = when (this) {
        GuideHost.WINDOWS -> Icons.Rounded.DesktopWindows
        GuideHost.LINUX -> Icons.Rounded.Terminal
        GuideHost.MAC -> Icons.Rounded.LaptopMac
        GuideHost.ANDROID_TV -> Icons.Rounded.Tv
        GuideHost.SWITCH -> SwitchConsoleIcon
    }

private val GuideHost.hue: Hue
    get() = when (this) {
        GuideHost.WINDOWS -> Hue.BLUE
        GuideHost.LINUX -> Hue.ORANGE
        GuideHost.MAC -> Hue.SLATE
        GuideHost.ANDROID_TV -> Hue.GREEN
        GuideHost.SWITCH -> Hue.ROSE
    }

// Same icons, colours and names as the entries of the Connect page.
private val GuideLink.icon: ImageVector
    get() = when (this) {
        GuideLink.USB -> Icons.Rounded.Usb
        GuideLink.WIFI -> Icons.Rounded.Wifi
        GuideLink.BLUETOOTH -> Icons.Rounded.Bluetooth
    }

private val GuideLink.hue: Hue
    get() = when (this) {
        GuideLink.USB -> Hue.ORANGE
        GuideLink.WIFI -> Hue.TEAL
        GuideLink.BLUETOOTH -> Hue.BLUE
    }

private val GuideLink.label: String
    get() = when (this) {
        GuideLink.USB -> "USB"
        GuideLink.WIFI -> "Wi‑Fi"
        GuideLink.BLUETOOTH -> "Bluetooth"
    }

/**
 * The setup guide, full screen: welcome (first launch only), where to play, then the steps for
 * that device. [onDone]: closed; with a link when the user asked to go to its entry on the Connect
 * page, null when skipped or closed.
 */
@Composable
fun SetupGuideScreen(start: GuideStart, onDone: (GuideLink?) -> Unit) {
    val first = if (start == GuideStart.WELCOME) PAGE_WELCOME else PAGE_HOSTS
    var page by rememberSaveable(start) { mutableIntStateOf(first) }
    var host by rememberSaveable(start) { mutableStateOf(GuideHost.WINDOWS) }
    val wide = LocalConfiguration.current.screenWidthDp >= 600
    val p = LocalPalette.current
    BackHandler { if (page > first) page-- else onDone(null) }

    AppBackground {
        Column(
            Modifier.fillMaxSize().cutoutPadding().padding(horizontal = 16.dp, vertical = if (wide) 8.dp else 12.dp),
            verticalArrangement = Arrangement.spacedBy(if (wide) 8.dp else 12.dp),
        ) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                if (page > first) RoundIconButton(Icons.AutoMirrored.Rounded.ArrowBack, str(R.string.back), { page-- }, size = 40.dp)
                Text(
                    if (page == PAGE_WELCOME) "Mobilepad" else str(R.string.setup_title),
                    color = p.text, fontSize = 20.sp, fontWeight = FontWeight.Black, fontFamily = Rounded, maxLines = 1,
                )
                Spacer(Modifier.weight(1f))
                // The first launch can be skipped at any point; opened from the home screen, it is just closed.
                TextButton(onClick = { onDone(null) }) {
                    Text(str(if (start == GuideStart.WELCOME) R.string.setup_skip else R.string.close), color = p.muted)
                }
            }
            AnimatedContent(
                page,
                transitionSpec = { fadeIn(tween(180)) togetherWith fadeOut(tween(90)) },
                label = "guide",
                modifier = Modifier.weight(1f).fillMaxWidth(),
            ) { shown ->
                FadingColumn(Modifier.fillMaxSize(), spacing = 14.dp) {
                    when (shown) {
                        PAGE_WELCOME -> Welcome(wide) { page = PAGE_HOSTS }
                        PAGE_HOSTS -> Hosts { host = it; page = PAGE_STEPS }
                        else -> Steps(guidePlan(host), wide, onDone)
                    }
                    Spacer(Modifier.height(4.dp))
                }
            }
        }
    }
}

@Composable
private fun Heading(text: String) {
    Text(text, color = LocalPalette.current.text, fontSize = 26.sp, lineHeight = 31.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
}

@Composable
private fun Body(text: String, modifier: Modifier = Modifier) {
    Text(text, color = LocalPalette.current.muted, fontSize = 14.sp, lineHeight = 20.sp, fontFamily = Rounded, modifier = modifier)
}

// ---------------------------------------------------------------- 1 · welcome

@Composable
private fun Welcome(wide: Boolean, onStart: () -> Unit) {
    Heading(str(R.string.setup_welcome_title))
    Body(str(R.string.setup_welcome_body))
    val phone: @Composable (Modifier) -> Unit = { m ->
        Half(Icons.Rounded.SportsEsports, Hue.VIOLET, str(R.string.setup_half_phone_title), str(R.string.setup_half_phone), m)
    }
    val computer: @Composable (Modifier) -> Unit = { m ->
        Half(Icons.Rounded.Computer, Hue.ORANGE, str(R.string.setup_half_pc_title), str(R.string.setup_half_pc), m)
    }
    val bluetooth: @Composable (Modifier) -> Unit = { m ->
        Half(Icons.Rounded.Bluetooth, Hue.BLUE, "Bluetooth", str(R.string.setup_half_bt), m)
    }
    if (wide) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            phone(Modifier.weight(1f)); computer(Modifier.weight(1f)); bluetooth(Modifier.weight(1f))
        }
    } else {
        phone(Modifier.fillMaxWidth()); computer(Modifier.fillMaxWidth()); bluetooth(Modifier.fillMaxWidth())
    }
    Button(onClick = onStart, modifier = Modifier.fillMaxWidth().height(50.dp)) { Text(str(R.string.setup_start)) }
}

@Composable
private fun Half(icon: ImageVector, hue: Hue, title: String, text: String, modifier: Modifier) {
    Row(
        modifier.glass(RoundedCornerShape(22.dp)).padding(14.dp),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        IconTile(icon, hue, 42.dp)
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(title, color = LocalPalette.current.text, fontSize = 16.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
            Text(text, color = LocalPalette.current.muted, fontSize = 13.sp, lineHeight = 18.sp, fontFamily = Rounded)
        }
    }
}

// ---------------------------------------------------------------- 2 · where to play

@Composable
private fun Hosts(onPick: (GuideHost) -> Unit) {
    Heading(str(R.string.setup_where))
    CardGrid(
        buildList<@Composable (Modifier) -> Unit> {
            GuideHost.entries.forEach { h ->
                add { m: Modifier -> Tile(h.icon, h.hue, str(h.label), str(h.caption), selected = false, onClick = { onPick(h) }, modifier = m) }
            }
        },
        minWidth = 150.dp,
        spacing = 10.dp,
    )
}

// ---------------------------------------------------------------- 3 · steps

@Composable
private fun Steps(plan: GuidePlan, wide: Boolean, onDone: (GuideLink?) -> Unit) {
    Heading(str(R.string.setup_play_on, str(plan.host.label)))
    // Landscape: the routes side by side, each as wide as the other.
    if (wide && plan.routes.size > 1) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.Top) {
            plan.routes.forEach { RouteCard(it, Modifier.weight(1f), onDone) }
        }
    } else {
        plan.routes.forEach { RouteCard(it, Modifier.fillMaxWidth(), onDone) }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RouteCard(route: GuideRoute, modifier: Modifier, onDone: (GuideLink?) -> Unit) {
    val p = LocalPalette.current
    val recommended = route.tag == GuideTag.RECOMMENDED
    Column(modifier.glass().padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        if (route.tag != GuideTag.NONE) {
            Text(
                str(if (recommended) R.string.setup_recommended else R.string.setup_alternative),
                color = if (recommended) AccentBright else p.muted,
                fontSize = 12.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded,
                modifier = Modifier.clip(PillShape).background(if (recommended) Accent.copy(alpha = 0.22f) else p.surfaceHigh)
                    .padding(horizontal = 10.dp, vertical = 3.dp),
            )
        }
        Text(str(route.title), color = p.text, fontSize = 18.sp, lineHeight = 23.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
        var number = 0
        route.steps.forEach { step ->
            if (step.link == null) number++
            StepRow(step, number)
        }
        route.note?.let { Note(str(it)) }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            route.links.forEach { link ->
                val content: @Composable () -> Unit = {
                    Icon(link.icon, null, Modifier.size(20.dp)); Spacer(Modifier.width(8.dp))
                    Text(str(R.string.setup_go, link.label), maxLines = 1)
                }
                // The alternative stays quieter than the recommended way.
                if (route.tag == GuideTag.ALTERNATIVE) OutlinedButton(onClick = { onDone(link) }, modifier = Modifier.height(46.dp)) { content() }
                else Button(onClick = { onDone(link) }, modifier = Modifier.height(46.dp)) { content() }
            }
        }
    }
}

/** A numbered step; a step for one link (cable, Wi-Fi) carries that link's icon instead. */
@Composable
private fun StepRow(step: GuideStep, number: Int) {
    val p = LocalPalette.current
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        if (step.link != null) {
            IconTile(step.link.icon, step.link.hue, 26.dp)
        } else {
            Box(Modifier.size(26.dp).clip(CircleShape).background(p.surfaceHigh), contentAlignment = Alignment.Center) {
                Text("$number", color = p.text, fontSize = 13.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
            }
        }
        Column(Modifier.weight(1f).padding(top = 3.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(
                str(step.text, *step.args.map { str(it) }.toTypedArray()),
                color = p.text, fontSize = 14.sp, lineHeight = 20.sp, fontFamily = Rounded,
            )
            if (step.download) DownloadAddress()
        }
    }
}

/** The releases address, large enough to read across to the computer, with ways to send it there. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun DownloadAddress() {
    val p = LocalPalette.current
    val context = LocalContext.current
    Column(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(p.surfaceHigh).padding(horizontal = 14.dp, vertical = 12.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        SelectionContainer {
            Text(RELEASES_SHOWN, color = p.text, fontSize = 17.sp, lineHeight = 23.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
        }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            OutlinedButton(onClick = { shareLink(context) }) {
                Icon(Icons.Rounded.Share, null, Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Text(str(R.string.setup_share), maxLines = 1)
            }
            TextButton(onClick = { copyLink(context) }) {
                Icon(Icons.Rounded.ContentCopy, null, Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Text(str(R.string.setup_copy), maxLines = 1)
            }
        }
    }
}

private fun shareLink(context: Context) {
    val send = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, RELEASES_URL)
    runCatching { context.startActivity(Intent.createChooser(send, null)) }
}

private fun copyLink(context: Context) {
    val clipboard = context.getSystemService(ClipboardManager::class.java) ?: return
    clipboard.setPrimaryClip(ClipData.newPlainText("Mobilepad", RELEASES_URL))
    // Android 13 and later confirm a copy by themselves.
    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) Toast.makeText(context, str(R.string.setup_copied), Toast.LENGTH_SHORT).show()
}

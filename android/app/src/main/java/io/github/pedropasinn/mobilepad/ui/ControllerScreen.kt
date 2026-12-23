package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material3.Icon
import androidx.compose.runtime.saveable.rememberSaveable
import io.github.pedropasinn.mobilepad.macro.MacroConfig
import io.github.pedropasinn.mobilepad.ui.editor.MacroRow
import io.github.pedropasinn.mobilepad.ui.editor.WheelRow
import android.content.res.Configuration
import androidx.activity.compose.BackHandler
import androidx.compose.material.icons.rounded.Home
import androidx.compose.foundation.border
import kotlinx.coroutines.launch
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.wrapContentSize
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.LinkOff
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.material.icons.rounded.Bedtime
import androidx.compose.material.icons.rounded.Tv
import androidx.compose.material.icons.rounded.CenterFocusStrong
import androidx.compose.material.icons.rounded.DirectionsCar
import androidx.compose.material.icons.rounded.SportsEsports
import androidx.compose.material.icons.rounded.SwapHoriz
import androidx.compose.material.icons.rounded.OpenWith
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.ScreenRotation
import androidx.compose.material.icons.rounded.Sensors
import androidx.compose.material.icons.rounded.Vibration
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.boundsInRoot
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.auxscreen.AuxScreenView
import io.github.pedropasinn.mobilepad.input.GamepadInput
import io.github.pedropasinn.mobilepad.macro.RadialView
import io.github.pedropasinn.mobilepad.motion.AxisPreset
import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.str

private const val FACE_MASK = Buttons.A or Buttons.B or Buttons.X or Buttons.Y
private val DPAD_MASK = Buttons.DPAD_UP or Buttons.DPAD_DOWN or Buttons.DPAD_LEFT or Buttons.DPAD_RIGHT

/** What the in-game menu offers; null actions hide their tile. */
private class MenuActions(
    val onDisconnect: () -> Unit,
    val onHome: () -> Unit,
    val steering: Boolean,
    val onSteering: (() -> Unit)?,
    val motionSensor: Boolean,
    val onMotionSensor: (() -> Unit)?,
    val axisPreset: AxisPreset?,
    val onAxisPreset: (AxisPreset) -> Unit,
    val rumble: Boolean,
    val onRumble: (() -> Unit)?,
    val onRecenter: () -> Unit,
    val auxScreen: Boolean = false,
    val onAuxScreen: (() -> Unit)? = null,
)

/**
 * The controller as a handheld shell: Xbox-style layout in landscape, Game Boy-style
 * ([PortraitLayout]) when the screen is taller than wide. Every secondary function sits behind the
 * MENU button. [style]: colours and,
 * for an imported skin, its button artwork.
 */
@Composable
fun ControllerScreen(
    input: GamepadInput,
    status: String,
    radial: RadialView?,
    nintendoLayout: Boolean = false,
    style: SkinStyle = builtInStyle(SkinId.VIOLET, ""),
    statusKind: StatusKind = StatusKind.IDLE,
    /** How the phone is linked, shown as an icon under MENU. */
    link: Link = Link.NONE,
    onDisconnect: () -> Unit,
    /** To the home screen, leaving the connection up. */
    onHome: () -> Unit = {},
    /** Round trip to the PC in ms, shown in the menu; null when nobody measures it. */
    rttMs: Float? = null,
    onRadialTap: (Int) -> Unit = {},
    onRadialBack: () -> Unit = {},
    steering: Boolean = false,
    onSteering: (() -> Unit)? = null,
    onRecenter: () -> Unit = {},
    /** Joy-Con-style motion sensor on/off; null hides the option (no gyroscope). */
    motionSensor: Boolean = false,
    /** The motion sensor's samples reach something that reads them (a Switch; not the PC). */
    motionReachesTarget: Boolean = false,
    onMotionSensor: (() -> Unit)? = null,
    /** Motion axis preset while the sensor is on (null hides the switch). */
    axisPreset: AxisPreset? = null,
    onAxisPreset: (AxisPreset) -> Unit = {},
    /** Phone vibration for the game's rumble. */
    rumble: Boolean = true,
    onRumble: (() -> Unit)? = null,
    /** Macros and wheels, listed in the menu for reference. */
    macroConfig: MacroConfig? = null,
    onEditMacros: (() -> Unit)? = null,
    onOpenWheel: ((String) -> Unit)? = null,
    /** User layouts for each orientation, and the layout editor shown over the controller. */
    landscapeLayout: PadLayout = PadLayout(),
    portraitLayout: PadLayout = PadLayout(),
    onLayout: (portrait: Boolean, PadLayout) -> Unit = { _, _ -> },
    editingLayout: Boolean = false,
    onEditLayout: (() -> Unit)? = null,
    onEditLayoutDone: () -> Unit = {},
    /** Switches to the other saved layout (race ⇄ menus); null hides the menu entry. */
    onSwapLayout: (() -> Unit)? = null,
    /** Programs the PC offers to start, listed in the menu (empty hides the tab). */
    pcLaunchers: List<io.github.pedropasinn.mobilepad.net.PcLauncher> = emptyList(),
    onPcLaunch: (io.github.pedropasinn.mobilepad.net.PcLauncher) -> Unit = {},
    /** Puts a ready-made layout to use, picked in the menu. */
    onLayoutPreset: (landscape: PadLayout, portrait: PadLayout) -> Unit = { _, _ -> },
    /** Screenshots: the menu is already open. */
    startWithMenu: Boolean = false,
) {
    var menuOpen by remember { mutableStateOf(startWithMenu) }
    // Back never leaves the controller by accident mid-game: it opens the pause menu, where
    // "Leave" is; pressed again it closes the menu.
    BackHandler(enabled = !editingLayout) { menuOpen = !menuOpen }
    BackHandler(enabled = editingLayout && !menuOpen) { onEditLayoutDone() }
    var selectedPart by remember { mutableStateOf<String?>(null) }
    val partBounds = remember { androidx.compose.runtime.mutableStateMapOf<String, androidx.compose.ui.geometry.Rect>() }
    var portraitNow by remember { mutableStateOf(false) }
    // HOME is the menu button: a tap opens the menu, holding it presses Guide on the PC. A layout
    // without the system buttons gets a HOME of its own in the MENU part, which is never hidden then.
    val layoutNow = (if (portraitNow) portraitLayout else landscapeLayout).let {
        if (it[PadPart.MENU].hidden && it[PadPart.SYSTEM].hidden) it.with(PadPart.MENU, it[PadPart.MENU].copy(hidden = false)) else it
    }
    val systemShown = !layoutNow[PadPart.SYSTEM].hidden
    val holdScope = androidx.compose.runtime.rememberCoroutineScope()
    val home = remember { HomeGesture() }
    val homeTimer = remember { arrayOfNulls<kotlinx.coroutines.Job>(1) }
    // The PC's second screen is a part of the layout; the menu switch shows or hides it.
    // The PC's second screen only in a layout made with a place for it (see PadGeometry.hasScreenSlot):
    // elsewhere it stays off and the menu has no switch for it.
    var areaNow by remember { mutableStateOf(0f to 0f) }
    val screenSlot = areaNow.first > 0f && PadGeometry.hasScreenSlot(layoutNow, areaNow.first, areaNow.second, portraitNow)
    val auxScreen = screenSlot && !layoutNow[PadPart.SCREEN].hidden
    val onAuxScreen = if (screenSlot) {
        { onLayout(portraitNow, layoutNow.with(PadPart.SCREEN, layoutNow[PadPart.SCREEN].copy(hidden = auxScreen))) }
    } else null
    val layoutScope = PadLayoutScope(
        layoutNow,
        editingLayout, selectedPart.takeIf { editingLayout }, partBounds,
    )
    val actions = MenuActions(
        onDisconnect, onHome, steering, onSteering, motionSensor, onMotionSensor,
        axisPreset, onAxisPreset, rumble, onRumble, onRecenter, auxScreen, onAuxScreen,
    )
    fun button(mask: Int): (Boolean) -> Unit =
        if (mask == Buttons.GUIDE) { down ->
            homeTimer[0]?.cancel()
            if (down) {
                home.press()
                homeTimer[0] = holdScope.launch {
                    kotlinx.coroutines.delay(GUIDE_HOLD_MS)
                    if (home.holdElapsed()) input.touch { it.with(Buttons.GUIDE, true) }
                }
            } else when (home.release()) {
                HomeGesture.Release.OPEN_MENU -> menuOpen = true
                HomeGesture.Release.RELEASE_GUIDE -> input.touch { it.with(Buttons.GUIDE, false) }
                HomeGesture.Release.NOTHING -> Unit
            }
        }
        else { down -> input.touch { it.with(mask, down) } }
    val labels = ActiveButtonNames.value.labels()
    val shell = style.colors

    CompositionLocalProvider(
        LocalSkin provides shell, LocalSkinParts provides style.parts, LocalPadLayout provides layoutScope,
        LocalHomeStatus provides HomeStatus(statusKind, link, status),
    ) {
        ConnectionBuzz(statusKind)
        Box(
            Modifier
                .fillMaxSize()
                .background(Brush.verticalGradient(listOf(shell.shellTop, shell.shellBottom))),
        ) {
            BoxWithConstraints(Modifier.fillMaxSize().cutoutPadding()) {
                val menuBlock: @Composable () -> Unit = {
                    MenuBlock(labels.guide, menuContent(systemShown, steering, motionSensor, motionReachesTarget), onHome = button(Buttons.GUIDE), onRecenter = onRecenter)
                }
                val portrait = maxHeight > maxWidth
                val area = maxWidth.value to maxHeight.value
                if (area != areaNow) androidx.compose.runtime.SideEffect { areaNow = area }
                // Floating sticks: their halves of the screen, under every control.
                if (!editingLayout) {
                    val lay = layoutScope.layout
                    val base = if (maxHeight > maxWidth) (maxWidth * 0.40f).coerceAtMost(170.dp) else (maxHeight * 0.42f).coerceAtMost(190.dp)
                    if (lay[PadPart.LSTICK].floating) FloatingStickZone(true, base * lay[PadPart.LSTICK].scale, { x, y ->
                        input.touch { it.copy(leftX = ControllerState.axis(x), leftY = ControllerState.axis(y)) }
                    }, onHeld = { FloatingHeld[PadPart.LSTICK] = it })
                    if (lay[PadPart.RSTICK].floating) FloatingStickZone(false, base * 0.85f * lay[PadPart.RSTICK].scale, { x, y ->
                        input.touch { it.copy(rightX = ControllerState.axis(x), rightY = ControllerState.axis(y)) }
                    }, onHeld = { FloatingHeld[PadPart.RSTICK] = it })
                }
                // Above the floating zones, so a touch on the second screen goes to the PC and not to a stick.
                if (auxScreen || (editingLayout && layoutNow[PadPart.SCREEN].slot && !layoutNow[PadPart.SCREEN].hidden)) ScreenPart(maxWidth, maxHeight, portrait, live = true)
                if (portrait != portraitNow) { portraitNow = portrait; partBounds.clear(); selectedPart = null }
                if (portrait) {
                    PortraitLayout(input, labels, maxWidth, menuBlock, ::button)
                } else {
                    LandscapeLayout(input, labels, maxHeight, menuBlock, ::button)
                }
                CustomButtonsLayer(layoutScope.layout.buttons, input, maxWidth, maxHeight, enabled = !editingLayout, onSwap = { onSwapLayout?.invoke() })
            }

            if (editingLayout) {
                PadLayoutEditor(
                    layoutScope,
                    onSelect = { selectedPart = it },
                    onChange = { onLayout(portraitNow, it) },
                    onDone = { selectedPart = null; onEditLayoutDone() },
                )
            }
            // Above the black layer: the wheel must stay visible in OLED mode.
            radial?.let {
                Box(Modifier.fillMaxSize().background(Color.Black.copy(alpha = 0.78f)))
                RadialMenuOverlay(it, nintendoLayout = nintendoLayout, onTap = onRadialTap, onBack = onRadialBack)
            }
            AnimatedVisibility(menuOpen, enter = fadeIn(), exit = fadeOut()) {
                val screen = rememberPresetScreen()
                ControllerMenu(
                    if (statusKind == StatusKind.CONNECTED && rttMs != null) "$status · ${latencyWords(rttMs)}" else status,
                    statusKind, actions, macroConfig, onEditMacros, onOpenWheel, onEditLayout, onSwapLayout, pcLaunchers, onPcLaunch,
                    layouts = { LayoutPresetPicker(style, screen, landscapeLayout, portraitLayout) { l, p -> onLayoutPreset(l, p); menuOpen = false } },
                    onClose = { menuOpen = false },
                )
            }
        }
    }
}

/**
 * The MENU part: HOME where the layout has no system buttons, and the recenter shortcut while
 * motion is on. With neither it draws nothing and leaves no outline in the layout editor.
 */
@Composable
private fun MenuBlock(guide: SysKey, content: MenuContent, onHome: (Boolean) -> Unit, onRecenter: () -> Unit) {
    val scope = LocalPadLayout.current
    if (content.empty) {
        // Keeps the part's room: the system buttons under it and the presets' offsets stay put.
        androidx.compose.runtime.SideEffect { scope?.bounds?.remove(PadPart.MENU) }
        Spacer(Modifier.size(64.dp, 56.dp))
        return
    }
    val home = content.home
    val recenter = content.recenter
    // The height the presets count on, whatever is inside.
    Row(
        Modifier.tweak(PadPart.MENU).height(56.dp),
        horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically,
    ) {
        if (home) {
            HomeRing(CircleShape) { ink ->
                PadButton(guide.name, onHome, Modifier.size(38.dp), color = ink, fontSize = guide.font, icon = guide.icon ?: Icons.Rounded.Home, part = Buttons.GUIDE)
            }
        }
        if (recenter) {
            PadButton(str(R.string.menu_recenter), { if (it) onRecenter() }, Modifier.size(26.dp),
                icon = Icons.Rounded.CenterFocusStrong, fontSize = 12, selected = true)
        }
    }
}

/** The connection, as HOME shows it: its kind picks the colour of the ring, its state how it glows. */
internal class HomeStatus(val kind: StatusKind, val link: Link, val words: String)

/**
 * The lit ring around HOME: one colour for each kind of connection (orange by cable, teal over
 * Wi-Fi, blue over Bluetooth), steady while connected, pulsing while it connects, red when it
 * dropped, grey with no connection; connected, HOME's mark lights up too. The words stay for
 * screen readers.
 */
@Composable
private fun HomeRing(shape: androidx.compose.ui.graphics.Shape, content: @Composable (ink: Color) -> Unit) {
    val st = LocalHomeStatus.current
    if (st == null) { content(Color.Unspecified); return }
    val color = linkColor(st.kind, st.link)
    val pulse by androidx.compose.animation.core.rememberInfiniteTransition(label = "home").animateFloat(
        1f, 0.25f,
        androidx.compose.animation.core.infiniteRepeatable(androidx.compose.animation.core.tween(650), androidx.compose.animation.core.RepeatMode.Reverse),
        label = "home",
    )
    val glow = ringGlow(st.kind, pulse)
    Box(
        Modifier
            .border(5.dp, color.copy(alpha = 0.22f * glow), shape)
            .padding(2.dp)
            .border(2.5.dp, color.copy(alpha = glow), shape)
            .padding(4.5.dp)
            .semantics { contentDescription = st.words },
        contentAlignment = Alignment.Center,
    ) { content(homeInk(st.kind, st.link)) }
}

/** Landscape layout; also drawn, scaled down, by [ControllerPreview]. */
@Composable
private fun BoxScope.LandscapeLayout(
    input: GamepadInput,
    labels: PadLabels,
    maxHeight: Dp,
    menuBlock: @Composable () -> Unit,
    button: (Int) -> (Boolean) -> Unit,
) {
    val stick = (maxHeight * 0.42f).coerceAtMost(190.dp)
    val face = (maxHeight * 0.14f).coerceIn(48.dp, 72.dp)

    // Shoulders and triggers
    Row(Modifier.align(Alignment.TopStart).padding(12.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        PadButton(labels.lt, { d -> input.touch { it.copy(leftTrigger = if (d) 255 else 0) } },
            Modifier.tweak(PadPart.LT).width(96.dp).height(50.dp), TriggerShape, fontSize = 15, part = Part.LT)
        PadButton(labels.lb, button(Buttons.LEFT_SHOULDER), Modifier.tweak(PadPart.LB).width(96.dp).height(50.dp), PillShape, fontSize = 15, part = Buttons.LEFT_SHOULDER)
    }
    Row(Modifier.align(Alignment.TopEnd).padding(12.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        PadButton(labels.rb, button(Buttons.RIGHT_SHOULDER), Modifier.tweak(PadPart.RB).width(96.dp).height(50.dp), PillShape, fontSize = 15, part = Buttons.RIGHT_SHOULDER)
        PadButton(labels.rt, { d -> input.touch { it.copy(rightTrigger = if (d) 255 else 0) } },
            Modifier.tweak(PadPart.RT).width(96.dp).height(50.dp), TriggerShape, fontSize = 15, part = Part.RT)
    }

    // Centre, between the shoulder groups and above the sticks: MENU and status, the system
    // buttons, then the wordmark in the free space between the sticks.
    Column(
        Modifier.align(Alignment.TopCenter).padding(top = 12.dp, start = 222.dp, end = 222.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        menuBlock()
        SystemButtons(labels, button)
        Wordmark()
    }

    // Left side: stick + D-pad + L3
    Stick(
        onMove = { x, y -> input.touch { it.copy(leftX = ControllerState.axis(x), leftY = ControllerState.axis(y)) } },
        modifier = Modifier.align(Alignment.CenterStart).offset(x = 36.dp, y = (-6).dp).tweak(PadPart.LSTICK),
        size = stick,
    )
    DPad(
        onChange = { mask -> input.touch { it.copy(buttons = (it.buttons and DPAD_MASK.inv()) or mask) } },
        modifier = Modifier.align(Alignment.BottomStart).offset(x = stick + 40.dp, y = (-16).dp).tweak(PadPart.DPAD),
        size = (stick * 0.8f),
    )
    PadButton("L3", button(Buttons.LEFT_THUMB),
        Modifier.align(Alignment.BottomStart).offset(x = 20.dp, y = (-18).dp).tweak(PadPart.L3).size(46.dp), fontSize = 13)

    // Right side: ABXY + stick + R3
    FaceButtons(labels, face, input, Modifier.align(Alignment.CenterEnd).offset(x = (-36).dp, y = (-20).dp))
    Stick(
        onMove = { x, y -> input.touch { it.copy(rightX = ControllerState.axis(x), rightY = ControllerState.axis(y)) } },
        modifier = Modifier.align(Alignment.BottomEnd).offset(x = -(face * 3 + 56.dp), y = (-12).dp).tweak(PadPart.RSTICK),
        size = stick * 0.85f,
    )
    PadButton("R3", button(Buttons.RIGHT_THUMB),
        Modifier.align(Alignment.BottomEnd).offset(x = (-20).dp, y = (-18).dp).tweak(PadPart.R3).size(46.dp), fontSize = 13)
}

/**
 * The PC's second screen ([AuxScreenView]) as one more part of the layout: under the controls, at
 * its place in [PadGeometry] moved and resized by the user's tweak. It exists only in a layout that
 * has a [PadPart.SCREEN] entry (the menu switch or a preset adds it). [live] false, and while
 * editing, a plain panel stands in for the video.
 */
@Composable
private fun ScreenPart(w: Dp, h: Dp, portrait: Boolean, live: Boolean) {
    val scope = LocalPadLayout.current ?: return
    if (PadPart.SCREEN !in scope.layout.tweaks) {
        if (PadPart.SCREEN in scope.bounds) androidx.compose.runtime.SideEffect { scope.bounds.remove(PadPart.SCREEN) }
        return
    }
    val t = scope.layout[PadPart.SCREEN]
    if (t.hidden) {
        if (PadPart.SCREEN in scope.bounds) androidx.compose.runtime.SideEffect { scope.bounds.remove(PadPart.SCREEN) }
        return
    }
    val b = PadGeometry.defaults(w.value, h.value, portrait).getValue(PadPart.SCREEN).tweaked(t)
    val place = Modifier.offset(b.x.dp, b.y.dp).size(b.w.dp, b.h.dp)
    if (live && !scope.editing) {
        AuxScreenView(place)
    } else {
        // The stand-in has the picture's own shape (the last one the PC announced), as the live one.
        val shape = io.github.pedropasinn.mobilepad.auxscreen.AuxScreenClient.lastSize
        Box(place, contentAlignment = Alignment.Center) {
            Box(
                Modifier.aspectRatio(shape.width.toFloat() / shape.height.coerceAtLeast(1))
                    .then(if (scope.editing) Modifier.onGloballyPositioned { scope.bounds[PadPart.SCREEN] = it.boundsInRoot() } else Modifier)
                    .background(Color.Black.copy(alpha = 0.6f), RoundedCornerShape(10.dp)),
                contentAlignment = Alignment.Center,
            ) { Icon(Icons.Rounded.Tv, null, tint = Color.White.copy(alpha = 0.6f), modifier = Modifier.size(28.dp)) }
        }
    }
}

/**
 * The controller in miniature, exactly as it will look: the real landscape layout drawn at a phone
 * size ([screen], 780 × 360 dp unless known) and scaled to fit. Touches go to [onClick], never to
 * the buttons.
 */
@Composable
fun ControllerPreview(
    style: SkinStyle,
    modifier: Modifier = Modifier,
    layout: PadLayout = PadLayout(),
    onClick: (() -> Unit)? = null,
    screen: DpSize = DpSize(780.dp, 360.dp),
) {
    val input = remember { GamepadInput() }
    Box(modifier.aspectRatio(screen.width / screen.height).clip(RoundedCornerShape(14.dp))) {
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val k = maxWidth / screen.width
            CompositionLocalProvider(LocalSkin provides style.colors, LocalSkinParts provides style.parts, LocalPadLayout provides PadLayoutScope(layout, false, null)) {
                Box(
                    Modifier
                        .wrapContentSize(Alignment.TopStart, unbounded = true)
                        .requiredSize(screen)
                        .graphicsLayer { scaleX = k; scaleY = k; transformOrigin = TransformOrigin(0f, 0f) }
                        .background(Brush.verticalGradient(listOf(style.colors.shellTop, style.colors.shellBottom))),
                ) {
                    ScreenPart(screen.width, screen.height, false, live = false)
                    LandscapeLayout(input, ActiveButtonNames.value.labels(), screen.height, { MenuBlock(ActiveButtonNames.value.labels().guide, MenuContent(home = false, recenter = false), {}, {}) }) { { } }
                    CustomButtonsLayer(layout.buttons, input, screen.width, screen.height)
                }
            }
        }
        // Above the controls: the miniature is not playable.
        Box(Modifier.matchParentSize().then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier.pointerInput(Unit) {}))
    }
}

/** A system button as the console prints it: name (read aloud), mark inside, size and shape. */
private class SysKey(val name: String, val icon: ImageVector?, val w: Int, val h: Int, val round: Boolean, val font: Int)

/** A face button's mark: text, or a symbol drawn in its own colour (PlayStation). */
private class FaceMark(val text: String, val icon: ImageVector? = null, val color: Color = Color.Unspecified)

/** Printing for each console; positions stay the same, only what is printed changes. */
private class PadLabels(
    val lt: String, val lb: String, val rb: String, val rt: String,
    val back: SysKey, val guide: SysKey, val start: SysKey,
    val a: FaceMark, val b: FaceMark, val x: FaceMark, val y: FaceMark,
)

private val XBOX = PadLabels(
    "LT", "LB", "RB", "RT",
    SysKey("View", XboxView, 32, 32, true, 14), SysKey("Guide", XboxGuide, 40, 40, true, 20), SysKey("Menu", ThreeLines, 32, 32, true, 14),
    // Letters in their colours, as on the controller.
    FaceMark("A", color = Color(0xFF6CD43A)), FaceMark("B", color = Color(0xFFFF5A5F)),
    FaceMark("X", color = Color(0xFF4F9BFF)), FaceMark("Y", color = Color(0xFFFFCB3D)),
)
// Nintendo printing: the east button is A, the south one B.
private val NINTENDO = PadLabels(
    "ZL", "L", "R", "ZR",
    SysKey("−", NinMinus, 30, 30, true, 14), SysKey("HOME", NinHome, 36, 36, true, 16), SysKey("+", NinPlus, 30, 30, true, 14),
    FaceMark("B"), FaceMark("A"), FaceMark("Y"), FaceMark("X"),
)
// PlayStation printing: cross south, circle east, square west, triangle north, each in its colour.
private val PLAYSTATION = PadLabels(
    "L2", "L1", "R1", "R2",
    SysKey("Share", PsShare, 40, 24, false, 12), SysKey("PS", null, 36, 36, true, 12), SysKey("Options", ThreeLines, 40, 24, false, 12),
    FaceMark("✕", PsCross, Color(0xFF7CA8FF)), FaceMark("○", PsCircle, Color(0xFFFF6A6A)),
    FaceMark("□", PsSquare, Color(0xFFF39BD0)), FaceMark("△", PsTriangle, Color(0xFF3FD0A8)),
)

/** Which console's names are printed on the controller; [AUTO] follows the connection. */
enum class ButtonNames { AUTO, XBOX, PLAYSTATION, NINTENDO }

private fun ButtonNames.labels() = when (this) {
    ButtonNames.NINTENDO -> NINTENDO
    ButtonNames.PLAYSTATION -> PLAYSTATION
    else -> XBOX
}

/**
 * Names in use right now ([ButtonNames.AUTO] already resolved), set by the activity; the
 * controller and every miniature print them.
 */
val ActiveButtonNames = androidx.compose.runtime.mutableStateOf(ButtonNames.XBOX)

@Composable
private fun FaceButtons(labels: PadLabels, face: Dp, input: GamepadInput, modifier: Modifier = Modifier) {
    // A skin with its own coloured buttons keeps its ink; otherwise symbols use their colour.
    val ownColours = LocalSkin.current.faceColors != null
    var held by remember { mutableIntStateOf(0) }
    @Composable
    fun Face(m: FaceMark, mask: Int, place: Modifier) = PadButton(
        m.text, {}, place.size(face), fontSize = 20, part = mask,
        icon = m.icon, color = if (ownColours) Color.Unspecified else m.color, held = held and mask != 0,
    )
    Box(modifier.tweak(PadPart.FACE).size(face * 3).faceTouch { mask ->
        held = mask
        input.touch { it.copy(buttons = (it.buttons and FACE_MASK.inv()) or mask) }
    }) {
        Face(labels.y, Buttons.Y, Modifier.align(Alignment.TopCenter))
        Face(labels.x, Buttons.X, Modifier.align(Alignment.CenterStart))
        Face(labels.b, Buttons.B, Modifier.align(Alignment.CenterEnd))
        Face(labels.a, Buttons.A, Modifier.align(Alignment.BottomCenter))
    }
}

/** The connection HOME shows as its ring; null where there is none (the layout preview). */
private val LocalHomeStatus = androidx.compose.runtime.compositionLocalOf<HomeStatus?> { null }

/** Back / Guide / Start shaped and marked like the chosen console's, the mark inside the button. */
@Composable
private fun SystemButtons(labels: PadLabels, button: (Int) -> (Boolean) -> Unit) {
    Row(Modifier.tweak(PadPart.SYSTEM), horizontalArrangement = Arrangement.spacedBy(18.dp), verticalAlignment = Alignment.CenterVertically) {
        for ((key, mask) in listOf(labels.back to Buttons.BACK, labels.guide to Buttons.GUIDE, labels.start to Buttons.START)) {
            val shape = if (key.round) CircleShape else PillShape
            val key0: @Composable (Color) -> Unit = { ink ->
                PadButton(key.name, button(mask), Modifier.size(key.w.dp, key.h.dp), shape, color = ink, fontSize = key.font, icon = key.icon, part = mask)
            }
            if (mask == Buttons.GUIDE) HomeRing(shape, key0) else key0(Color.Unspecified)
        }
    }
}

@Composable
private fun Wordmark() {
    Text(
        "MOBILEPAD",
        color = LocalSkin.current.shellInk.copy(alpha = 0.7f),
        fontSize = 12.sp,
        fontWeight = FontWeight.Black,
        fontFamily = Rounded,
        letterSpacing = 4.sp,
        modifier = Modifier.tweak(PadPart.WORDMARK),
    )
}

/** Vertical, Game Boy-style layout: MENU and status on top, controls in the lower part. */
@Composable
private fun PortraitLayout(
    input: GamepadInput,
    labels: PadLabels,
    width: Dp,
    menuBlock: @Composable () -> Unit,
    button: (Int) -> (Boolean) -> Unit,
) {
    val stick = (width * 0.40f).coerceAtMost(170.dp)
    val face = (width * 0.15f).coerceIn(48.dp, 68.dp)
    Column(
        Modifier.fillMaxSize().padding(horizontal = 16.dp, vertical = 14.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        menuBlock()
        Spacer(Modifier.weight(1f))
        Wordmark()
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                PadButton(labels.lt, { d -> input.touch { it.copy(leftTrigger = if (d) 255 else 0) } },
                    Modifier.tweak(PadPart.LT).width(72.dp).height(46.dp), TriggerShape, fontSize = 14, part = Part.LT)
                PadButton(labels.lb, button(Buttons.LEFT_SHOULDER), Modifier.tweak(PadPart.LB).width(72.dp).height(46.dp), PillShape, fontSize = 14, part = Buttons.LEFT_SHOULDER)
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                PadButton(labels.rb, button(Buttons.RIGHT_SHOULDER), Modifier.tweak(PadPart.RB).width(72.dp).height(46.dp), PillShape, fontSize = 14, part = Buttons.RIGHT_SHOULDER)
                PadButton(labels.rt, { d -> input.touch { it.copy(rightTrigger = if (d) 255 else 0) } },
                    Modifier.tweak(PadPart.RT).width(72.dp).height(46.dp), TriggerShape, fontSize = 14, part = Part.RT)
            }
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Stick(
                onMove = { x, y -> input.touch { it.copy(leftX = ControllerState.axis(x), leftY = ControllerState.axis(y)) } },
                modifier = Modifier.tweak(PadPart.LSTICK),
                size = stick,
            )
            Stick(
                onMove = { x, y -> input.touch { it.copy(rightX = ControllerState.axis(x), rightY = ControllerState.axis(y)) } },
                modifier = Modifier.tweak(PadPart.RSTICK),
                size = stick * 0.85f,
            )
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            DPad(
                onChange = { mask -> input.touch { it.copy(buttons = (it.buttons and DPAD_MASK.inv()) or mask) } },
                modifier = Modifier.tweak(PadPart.DPAD),
                size = stick * 0.9f,
            )
            FaceButtons(labels, face, input)
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.Top) {
            PadButton("L3", button(Buttons.LEFT_THUMB), Modifier.tweak(PadPart.L3).size(44.dp), fontSize = 13)
            SystemButtons(labels, button)
            PadButton("R3", button(Buttons.RIGHT_THUMB), Modifier.tweak(PadPart.R3).size(44.dp), fontSize = 13)
        }
    }
}

/**
 * In-game menu, like a console pause screen: the main actions on one side, quick settings and a
 * reference of the macros and wheels on the other. Taps outside the panel close it.
 */
@Composable
private fun ControllerMenu(
    status: String,
    statusKind: StatusKind,
    a: MenuActions,
    macros: MacroConfig?,
    onEditMacros: (() -> Unit)?,
    onOpenWheel: ((String) -> Unit)?,
    onEditLayout: (() -> Unit)?,
    onSwapLayout: (() -> Unit)?,
    pcLaunchers: List<io.github.pedropasinn.mobilepad.net.PcLauncher>,
    onPcLaunch: (io.github.pedropasinn.mobilepad.net.PcLauncher) -> Unit,
    layouts: @Composable () -> Unit,
    onClose: () -> Unit,
) {
    val p = LocalPalette.current
    var tab by rememberSaveable { mutableStateOf("quick") }
    BoxWithConstraints(
        Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.66f))
            .clickable(remember { MutableInteractionSource() }, indication = null, onClick = onClose),
        contentAlignment = Alignment.Center,
    ) {
        val wide = maxWidth > maxHeight
        val panel = Modifier
            .padding(if (wide) 14.dp else 12.dp)
            .widthIn(max = 900.dp)
            .fillMaxHeight(if (wide) 1f else 0.92f)
            .clip(RoundedCornerShape(30.dp))
            .background(p.background.copy(alpha = 0.94f))
            .glass(RoundedCornerShape(30.dp))
            // Swallows taps on the panel itself.
            .clickable(remember { MutableInteractionSource() }, indication = null) {}
            .padding(16.dp)

        val actions: @Composable (Boolean) -> Unit = { column ->
            val items = buildList {
                add(Triple(Icons.Rounded.PlayArrow, Hue.GREEN, str(R.string.menu_resume)) to onClose)
                onSwapLayout?.let { add(Triple(Icons.Rounded.SwapHoriz, Hue.ORANGE, str(R.string.layout_swap)) to { onClose(); it() }) }
                onEditLayout?.let { add(Triple(Icons.Rounded.OpenWith, Hue.TEAL, str(R.string.layout_edit)) to { onClose(); it() }) }
                add(Triple(Icons.Rounded.Home, Hue.BLUE, str(R.string.menu_home)) to { onClose(); a.onHome() })
                if (statusKind != StatusKind.IDLE) add(Triple(Icons.Rounded.LinkOff, Hue.ROSE, str(R.string.play_disconnect)) to { onClose(); a.onDisconnect() })
            }
            if (column) {
                items.forEach { (t, action) -> ActionRow(t.first, t.second, t.third, primary = t.first == Icons.Rounded.PlayArrow, onClick = action) }
            } else {
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    items.forEach { (t, action) -> ActionTile(t.first, t.second, t.third, Modifier.weight(1f), onClick = action) }
                }
            }
        }
        val tabs: @Composable ColumnScope.() -> Unit = {
            Segmented(
                buildList {
                    add("quick" to str(R.string.nav_settings_short)); add("layouts" to str(R.string.menu_layouts))
                    // What the PC can start: the game library first, so the phone alone gets a session going.
                    if (pcLaunchers.isNotEmpty()) add("pc" to str(R.string.menu_pc))
                    add("macros" to str(R.string.nav_macros_short))
                },
                tab, { tab = it }, Modifier.fillMaxWidth(),
            )
            FadingColumn(Modifier.fillMaxWidth().weight(1f), spacing = 8.dp) {
                when {
                    tab == "pc" && pcLaunchers.isNotEmpty() -> pcLaunchers.forEach { l ->
                        ActionRow(Icons.Rounded.SportsEsports, Hue.VIOLET, l.name) { onClose(); onPcLaunch(l) }
                    }
                    tab == "layouts" -> layouts()
                    tab == "macros" -> MacroReference(onEditMacros?.let { { onClose(); it() } }, macros, onOpenWheel?.let { open -> { id: String -> onClose(); open(id) } })
                    else -> QuickSettings(a)
                }
            }
        }

        if (wide) {
            Row(panel, horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                Column(Modifier.width(250.dp).fillMaxHeight(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    // Title and status on one line: the actions below get the height.
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        Text(str(R.string.pad_menu_title), color = p.text, fontSize = 22.sp, fontWeight = FontWeight.Black, fontFamily = Rounded,
                            modifier = Modifier.padding(end = 6.dp))
                        Dot(statusColor(statusKind), 7.dp)
                        Text(status, color = p.muted, fontSize = 12.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    FadingColumn(Modifier.weight(1f), spacing = 6.dp) { actions(true) }
                }
                Column(Modifier.weight(1f).fillMaxHeight(), verticalArrangement = Arrangement.spacedBy(10.dp), content = tabs)
            }
        } else {
            Column(panel, verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text(str(R.string.pad_menu_title), color = p.text, fontSize = 22.sp, fontWeight = FontWeight.Black, fontFamily = Rounded)
                    StatusPill(status, statusKind, Modifier.weight(1f, fill = false))
                }
                actions(false)
                tabs()
            }
        }
    }
}

/** Switches for what is often changed mid-game. */
@Composable
private fun QuickSettings(a: MenuActions) {
    a.onRumble?.let { SwitchRow(Icons.Rounded.Vibration, Hue.ORANGE, str(R.string.menu_rumble), a.rumble) { it() } }
    a.onAuxScreen?.let { SwitchRow(Icons.Rounded.Tv, Hue.TEAL, str(R.string.menu_aux), a.auxScreen) { it() } }
    a.onSteering?.let { SwitchRow(Icons.Rounded.ScreenRotation, Hue.TEAL, str(R.string.menu_steering), a.steering) { it() } }
    a.onMotionSensor?.let { SwitchRow(Icons.Rounded.Sensors, Hue.VIOLET, str(R.string.menu_sensor), a.motionSensor) { it() } }
    a.axisPreset?.let { preset ->
        Column(Modifier.fillMaxWidth().glass(RoundedCornerShape(18.dp)).padding(12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            SectionLabel(str(R.string.menu_axes))
            Segmented(
                listOf(AxisPreset.KART to str(R.string.menu_axes_kart), AxisPreset.CAPPY to str(R.string.menu_axes_cappy)),
                preset, a.onAxisPreset, Modifier.fillMaxWidth(),
            )
        }
    }
    if (a.steering || a.motionSensor) {
        ActionRow(Icons.Rounded.CenterFocusStrong, Hue.SLATE, str(R.string.menu_recenter), onClick = a.onRecenter)
    }
}

/** What each macro and wheel does, to look up mid-game; a wheel can be opened from here. */
@Composable
private fun MacroReference(onEdit: (() -> Unit)?, config: MacroConfig?, onOpenWheel: ((String) -> Unit)?) {
    onEdit?.let { ActionRow(Icons.Rounded.AutoAwesome, Hue.ROSE, str(R.string.menu_macros_edit), onClick = it) }
    if (config == null || (config.macros.isEmpty() && config.radials.isEmpty())) {
        Note(str(R.string.no_macros))
        return
    }
    if (config.macros.isNotEmpty()) SectionLabel(str(R.string.nav_macros_short))
    config.macros.forEach { MacroRow(it) }
    if (config.radials.isNotEmpty()) SectionLabel(str(R.string.wheels))
    config.radials.values.forEach { menu -> WheelRow(menu, config, onOpenWheel?.let { open -> { open(menu.id) } }) }
}

@Composable
private fun SwitchRow(icon: ImageVector, hue: Hue, label: String, on: Boolean, onToggle: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().glass(RoundedCornerShape(18.dp), selected = on).clickable(onClick = onToggle).padding(horizontal = 12.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        IconTile(icon, if (on) hue else Hue.SLATE, 34.dp)
        Text(label, color = LocalPalette.current.text, fontSize = 15.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, modifier = Modifier.weight(1f))
        AppSwitch(on, { onToggle() })
    }
}

@Composable
private fun ActionRow(icon: ImageVector, hue: Hue, label: String, primary: Boolean = false, onClick: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(18.dp))
            .then(if (primary) Modifier.background(Brush.horizontalGradient(listOf(Color(0xFF9B6BFF), Color(0xFF6A2BE8)))) else Modifier.glass(RoundedCornerShape(18.dp)))
            .clickable(onClick = onClick).padding(horizontal = 12.dp, vertical = 5.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        if (primary) {
            Box(Modifier.size(30.dp), contentAlignment = Alignment.Center) { Icon(icon, null, tint = Color.White, modifier = Modifier.size(24.dp)) }
        } else IconTile(icon, hue, 30.dp)
        Text(label, color = if (primary) Color.White else LocalPalette.current.text, fontSize = 15.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded)
    }
}

@Composable
private fun ActionTile(icon: ImageVector, hue: Hue, label: String, modifier: Modifier, onClick: () -> Unit) {
    Column(
        modifier.glass(RoundedCornerShape(18.dp)).clickable(onClick = onClick).padding(vertical = 10.dp, horizontal = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        IconTile(icon, hue, 34.dp)
        Text(label, color = LocalPalette.current.text, fontSize = 11.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded,
            textAlign = TextAlign.Center, maxLines = 2, lineHeight = 13.sp, overflow = TextOverflow.Ellipsis)
    }
}

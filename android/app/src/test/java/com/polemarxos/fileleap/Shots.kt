package com.polemarxos.fileleap

import android.graphics.Bitmap
import android.graphics.Canvas
import androidx.activity.ComponentActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.unit.Density
import com.polemarxos.fileleap.core.*
import com.polemarxos.fileleap.core.State
import com.polemarxos.fileleap.ui.*
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/** Pictures of the screens, in both languages and with large text, into build/screens. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [34], application = android.app.Application::class, qualifiers = "w400dp-h866dp-xhdpi")
class Shots {
    @get:Rule val rule = createAndroidComposeRule<ComponentActivity>()

    private val pc get() = L("Home PC", "Υπολογιστής σπιτιού")
    private val devices get() = listOf(Device(Peer("a", pc, "windows"), true), Device(Peer("b", "Tablet", "android"), false))
    private fun row(id: String, out: Boolean, title: String, files: Int, total: Long, done: Long, s: State, err: String = "") = Row(id, out, pc, title, files, 0, total, done, 41e6, s, err, "")
    private val rows get() = listOf(
        row("1", true, L("Holiday video.mp4", "Βίντεο διακοπών.mp4"), 1, 2_400_000_000, 1_010_000_000, State.Running),
        row("2", false, L("Photos August", "Φωτογραφίες Αύγουστος"), 214, 1_300_000_000, 1_300_000_000, State.Done),
        row("3", true, L("Invoice.pdf", "Τιμολόγιο.pdf"), 1, 210_000, 0, State.Failed, "offline"))
    private val folder get() = L("Downloads", "Λήψεις") + " / FileLeap"

    private val screens: List<Pair<String, @Composable () -> Unit>> = listOf(
        "home" to { HomeScreen(HomeState(devices, "a", rows, folder), object : HomeActions {}) },
        "home-empty" to { HomeScreen(HomeState(emptyList(), "", emptyList(), folder, update = L("Update to 1.1.0", "Ενημέρωση σε 1.1.0"), note = L("This phone is not on a Wi-Fi network.", "Το κινητό δεν είναι σε δίκτυο Wi-Fi.")), object : HomeActions {}) },
        "home-xiaomi" to { HomeScreen(HomeState(devices, "a", rows, folder, autostart = true), object : HomeActions {}) },
        "welcome" to { WelcomeScreen(folder, true, {}, {}, {}) },
        "add" to { AddScreen(listOf(Nearby("x", "Laptop", "windows", "", 0, 0)), "", false, false, {}, {}, {}, {}) },
        "settings" to { SettingsScreen(SettingsState(L("My phone", "Το κινητό μου"), folder, true, true, false, true, "", "1.0.0", true), object : SettingsActions {}) },
        "code" to { QuestionDialog(Question(pc, "482 913")) },
        "share" to { PickScreen(devices, L("3 files", "3 αρχεία"), {}, {}, {}) },
    )

    @Test fun shots() {
        val dir = File(System.getProperty("outDir") ?: "build/screens").apply { mkdirs() }
        var now by mutableStateOf<Triple<Int, Float, Boolean>?>(null)
        rule.mainClock.autoAdvance = false
        rule.setContent {
            now?.let { (i, font, greek) ->
                key(i, font, greek) { CompositionLocalProvider(LocalDensity provides Density(LocalDensity.current.density, font)) { FileLeapTheme { Box(Modifier.fillMaxSize().background(C.Bg)) { screens[i].second() } } } }
            }
        }
        for ((g, font) in listOf(false to 1f, true to 1f, true to 1.4f)) for (i in screens.indices) {
            Lang.greek = g
            now = Triple(i, font, g)
            androidx.compose.runtime.snapshots.Snapshot.sendApplyNotifications()
            repeat(3) { rule.mainClock.advanceTimeBy(400); rule.waitForIdle() }
            rule.runOnIdle {
                // a dialog is a window of its own
                val v = org.robolectric.shadows.ShadowDialog.getLatestDialog()?.takeIf { it.isShowing }?.window?.decorView ?: rule.activity.window.decorView
                val b = Bitmap.createBitmap(v.width, v.height, Bitmap.Config.ARGB_8888)
                v.draw(Canvas(b))
                File(dir, "${if (g) "el" else "en"}${if (font > 1) "-big" else ""}-${screens[i].first}.png").outputStream().use { b.compress(Bitmap.CompressFormat.PNG, 90, it) }
            }
        }
        Lang.greek = false
    }
}

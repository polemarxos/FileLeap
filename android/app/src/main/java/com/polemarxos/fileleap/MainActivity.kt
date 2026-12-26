package com.polemarxos.fileleap

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.DocumentsContract
import android.provider.Settings
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.*
import androidx.core.content.IntentCompat
import androidx.lifecycle.lifecycleScope
import com.journeyapps.barcodescanner.CaptureActivity
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import com.polemarxos.fileleap.core.*
import com.polemarxos.fileleap.core.State
import com.polemarxos.fileleap.ui.*
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.IOException

class ScanActivity : CaptureActivity()

/** Start and stop are counted for both activities, and no other app may draw over a question. */
abstract class Base : ComponentActivity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        enableEdgeToEdge(androidx.activity.SystemBarStyle.dark(0), androidx.activity.SystemBarStyle.dark(0))
        if (Build.VERSION.SDK_INT >= 31) window.setHideOverlayWindows(true)
    }
    override fun onStart() { super.onStart(); App.onStart(this) }
    override fun onStop() { super.onStop(); App.onStop(this) }
}

class MainActivity : Base() {
    private var screen by mutableStateOf("home")
    private var selected by mutableStateOf("")
    private var version by mutableStateOf("")
    private var updating by mutableStateOf("")
    private var addStatus by mutableStateOf("")
    private var addFailed by mutableStateOf(false)
    private var addBusy by mutableStateOf(false)
    private var tick by mutableIntStateOf(0)
    private val prefs get() = Hub.prefs

    private val pickFiles = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        val p = current()
        if (p != null && uris.isNotEmpty()) { keep(uris); Hub.send(p, L("Files", "Αρχεία")) { Storage.files(applicationContext, uris) } }
    }
    private val pickFolder = registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { u ->
        val p = current()
        if (p != null && u != null) Hub.send(p, L("Folder", "Φάκελος")) { Storage.folder(applicationContext, u) }
    }
    private val pickSave = registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { u -> if (u != null) saveTo(u) }
    private val scan = registerForActivityResult(ScanContract()) { r -> r.contents?.let(::usedQr) }
    private val notify = registerForActivityResult(ActivityResultContracts.RequestPermission()) { TransferService.update(this) }

    /** The files must stay readable when this screen closes before they have been sent. */
    private fun keep(uris: List<Uri>) { for (u in uris) try { contentResolver.takePersistableUriPermission(u, Intent.FLAG_GRANT_READ_URI_PERMISSION) } catch (_: SecurityException) {} }

    private fun current() = prefs.peers.find { it.id == selected } ?: prefs.peers.firstOrNull()

    private fun saveTo(u: Uri) {
        // "Downloads" and cloud entries of the picker are lists, not real folders
        if (u.authority != "com.android.externalstorage.documents") return toast(L("Choose a folder from the phone's storage or the SD card, not from the shortcuts.", "Διάλεξε φάκελο από τον χώρο του κινητού ή την κάρτα SD, όχι από τις συντομεύσεις."))
        try {
            contentResolver.takePersistableUriPermission(u, Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION)
            val old = prefs.folder
            prefs.folder = u.toString()
            if (old != "" && old != u.toString()) try { contentResolver.releasePersistableUriPermission(Uri.parse(old), Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION) } catch (_: SecurityException) {}
        } catch (e: SecurityException) { toast(L("This folder can't be used. Choose another one.", "Αυτός ο φάκελος δεν μπορεί να χρησιμοποιηθεί. Διάλεξε άλλον.")) }
        tick++
    }

    /** The picker opens in the current folder, or in Documents: Android doesn't allow choosing Downloads itself. */
    private fun startAt(): Uri = if (prefs.folder != "") Uri.parse(prefs.folder).let { DocumentsContract.buildDocumentUriUsingTree(it, DocumentsContract.getTreeDocumentId(it)) }
        else DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", "primary:Documents")

    private val xiaomi = listOf("xiaomi", "redmi", "poco").any { Build.MANUFACTURER.equals(it, true) || Build.BRAND.equals(it, true) }

    /** Xiaomi's own list of apps that may start by themselves; if this version hides it, the app's page, which has the same switch. */
    private fun openAutostart() {
        toast(L("Find FileLeap and turn it on.", "Βρες το FileLeap και ενεργοποίησέ το."))
        try { startActivity(Intent().setClassName("com.miui.securitycenter", "com.miui.permcenter.autostart.AutoStartManagementActivity")) }
        catch (e: Exception) {
            Log.write("Autostart list didn't open: $e")
            startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
        }
    }

    private fun toast(s: String) = Toast.makeText(this, s, Toast.LENGTH_LONG).show()

    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        screen = b?.getString("screen") ?: if (prefs.welcomed) "home" else "welcome"
        if (intent?.action == ADD && b == null && prefs.welcomed) screen = "add"
        setContent { FileLeapTheme { Content() } }
    }
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); if (i.action == ADD && prefs.welcomed) screen = "add" }
    override fun onSaveInstanceState(o: Bundle) { super.onSaveInstanceState(o); o.putString("screen", screen) }
    override fun onStart() { super.onStart(); if (screen == "add") Hub.node.visible = true
        // also while the app stays open
        looking = lifecycleScope.launch { while (true) { lookForUpdate(); kotlinx.coroutines.delay(60_000) } }
    }
    override fun onStop() { looking?.cancel(); super.onStop() }
    private var looking: kotlinx.coroutines.Job? = null

    /** Every half hour; after a failure again in a minute. */
    private suspend fun lookForUpdate() {
        if (!prefs.checkUpdates || version != "" || System.currentTimeMillis() - prefs.lastCheck in 0..1_800_000) return
        try {
            version = withContext(Dispatchers.IO) { Updater.newer() } ?: ""
            prefs.lastCheck = System.currentTimeMillis()
        } catch (e: IOException) { Log.write("Looking for a new version failed: $e") }
    }

    private fun install() {
        if (updating != "") return
        if (Hub.isBusy) return toast(L("Wait until the files have arrived, then update.", "Περίμενε να ολοκληρωθεί η μεταφορά και μετά κάνε την ενημέρωση."))
        if (!Updater.canInstall(this)) { toast(L("Allow FileLeap to install its updates, then press again.", "Επίτρεψε στο FileLeap να εγκαθιστά τις ενημερώσεις του και πάτα ξανά.")); startActivity(Updater.allowIntent(this)); return }
        updating = "0%"
        lifecycleScope.launch {
            try {
                val f = withContext(Dispatchers.IO) { Updater.download(applicationContext, version) { updating = "$it%" } }
                startActivity(Updater.installIntent(this@MainActivity, f))
            } catch (e: IOException) { Log.write("Update failed: $e"); toast(L("The update didn't work: ", "Η ενημέρωση δεν έγινε: ") + e.message) }
            updating = ""
        }
    }

    private fun pair(a: () -> Unit) {
        addBusy = true; addFailed = false; addStatus = L("Connecting...", "Σύνδεση...")
        lifecycleScope.launch {
            val err = withContext(Dispatchers.IO) { try { a(); "" } catch (e: ProtocolException) { e.code } catch (e: IOException) { "error" } }
            addBusy = false
            addFailed = err != ""
            addStatus = if (err == "") "" else explain(err) + if (err == "offline" && Hub.lan.vpnBlocks) "\n" + vpnText() else ""
        }
    }
    private fun usedQr(text: String) = pair { Hub.node.pairWithQr(text) }

    private fun vpnText() = L("A VPN on this phone doesn't let FileLeap use the Wi-Fi directly. In the VPN app, exclude FileLeap.", "Ένα VPN στο κινητό δεν αφήνει το FileLeap να χρησιμοποιήσει απευθείας το Wi-Fi. Στην εφαρμογή του VPN βάλε εξαίρεση για το FileLeap.")

    private fun goto(s: String) {
        screen = s
        addStatus = ""
        Hub.node.visible = s == "add"
        Hub.nearbyChanged()
    }
    private fun shareWindowsPage() = startActivity(Intent.createChooser(
        Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_SUBJECT, L("FileLeap for Windows", "FileLeap για Windows")).putExtra(Intent.EXTRA_TEXT, "https://" + windowsPage() + "/"), null))
    private fun web(u: String) = try { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u))) } catch (_: android.content.ActivityNotFoundException) {}

    private fun askNotifications() { if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) notify.launch(Manifest.permission.POST_NOTIFICATIONS) }

    @Composable private fun Content() {
        val devices by Hub.devices.collectAsState()
        val rows by Hub.rows.collectAsState()
        val nearby by Hub.nearby.collectAsState()
        val question by Hub.question.collectAsState()
        val paired by Hub.paired.collectAsState()
        val changed by Hub.settingsChanged.collectAsState()
        val seen = remember { Hub.paired.value }
        LaunchedEffect(paired) { paired?.takeIf { it !== seen }?.let { selected = it.id; goto("home"); toast(L("Connected with ", "Συνδέθηκε: ") + it.name); askNotifications(); TransferService.update(this@MainActivity) } }
        LaunchedEffect(screen) { while (screen == "add") { kotlinx.coroutines.delay(2000); Hub.nearbyChanged(); if (App.visible && !Hub.node.visible && !addBusy) goto("home") } }
        BackHandler(screen != "home" && screen != "welcome") { goto("home") }
        key(tick, changed) {
            when (screen) {
                "welcome" -> WelcomeScreen(Storage.label(prefs), prefs.background, { pickSave.launch(startAt()) }, { prefs.background = it; tick++ }) { prefs.welcomed = true; goto("home") }
                "add" -> AddScreen(nearby, addStatus, addFailed, addBusy, { scan.launch(ScanOptions().setDesiredBarcodeFormats(ScanOptions.QR_CODE).setPrompt(L("The QR code on the computer's screen", "Το QR στην οθόνη του υπολογιστή")).setBeepEnabled(false).setOrientationLocked(false).setCaptureActivity(ScanActivity::class.java)) },
                    { n -> pair { Hub.node.pairWith(n) } }, { shareWindowsPage() }) { goto("home") }
                "settings" -> SettingsScreen(SettingsState(prefs.name, Storage.label(prefs), prefs.folder != "", prefs.background, prefs.askBefore, prefs.checkUpdates, prefs.language, BuildConfig.VERSION_NAME, xiaomi), object : SettingsActions {
                    override fun name(v: String) { if (v.isNotBlank()) prefs.name = v }
                    override fun folder() = pickSave.launch(startAt())
                    override fun downloads() { prefs.folder = ""; tick++ }
                    override fun background(v: Boolean) { prefs.background = v; if (v) askNotifications(); TransferService.update(this@MainActivity); tick++ }
                    override fun ask(v: Boolean) { prefs.askBefore = v; if (v) askNotifications(); tick++ }
                    override fun updates(v: Boolean) { prefs.checkUpdates = v; tick++ }
                    override fun language(v: String) { prefs.language = v; Lang.use(v); Notes.channels(this@MainActivity); TransferService.update(this@MainActivity); tick++ }
                    override fun autostart() = openAutostart()
                    override fun battery() { startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName"))) }
                    override fun log() { getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("FileLeap", Log.text())); toast(L("The error log was copied.", "Το αρχείο σφαλμάτων αντιγράφηκε.")) }
                    override fun site() { web("https://github.com/polemarxos/FileLeap") }
                    override fun back() = goto("home")
                })
                else -> HomeScreen(HomeState(devices, selected, rows, Storage.label(prefs),
                    if (Hub.lan.vpnBlocks && devices.none { it.online }) vpnText() else if (!Hub.lan.hasNetwork) L("This phone is not on a Wi-Fi network.", "Το κινητό δεν είναι σε δίκτυο Wi-Fi.") else "",
                    if (version == "") "" else if (updating != "") L("Downloading ", "Λήψη ") + updating else L("Update to ", "Ενημέρωση σε ") + version, xiaomi && prefs.background && devices.isNotEmpty() && !prefs.autostartSeen), object : HomeActions {
                    override fun select(id: String) { selected = id }
                    override fun files() = pickFiles.launch(arrayOf("*/*"))
                    override fun folder() = pickFolder.launch(null)
                    override fun add() = goto("add")
                    override fun windowsLink() = shareWindowsPage()
                    override fun settings() = goto("settings")
                    override fun remove(p: Peer) { Hub.node.forget(p); TransferService.update(this@MainActivity) }
                    override fun cancel(id: String) = Hub.cancel(id).let { }
                    override fun open(r: Row) = openResult(this@MainActivity, r.result)
                    override fun update() = install()
                    override fun autostart() = openAutostart()
                    override fun autostartDone() { prefs.autostartSeen = true; tick++ }
                })
            }
        }
        question?.let { QuestionDialog(it) }
    }

    companion object { const val ADD = "com.polemarxos.fileleap.ADD" }
}

/** Share > FileLeap in every app. */
class ShareActivity : Base() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        val i = intent
        val uris = when (i?.action) {
            Intent.ACTION_SEND -> listOfNotNull(IntentCompat.getParcelableExtra(i, Intent.EXTRA_STREAM, Uri::class.java))
            Intent.ACTION_SEND_MULTIPLE -> IntentCompat.getParcelableArrayListExtra(i, Intent.EXTRA_STREAM, Uri::class.java).orEmpty()
            else -> emptyList()
        }.filter { Storage.allowed(this, it) }
        if (uris.isEmpty()) {
            Toast.makeText(this, L("There is no file in what you shared.", "Δεν υπάρχει αρχείο σε αυτό που κοινοποίησες."), Toast.LENGTH_LONG).show()
            finish()
            return
        }
        setContent {
            FileLeapTheme {
                val devices by Hub.devices.collectAsState()
                PickScreen(devices, if (uris.size == 1) L("1 file", "1 αρχείο") else L("${uris.size} files", "${uris.size} αρχεία"), { p -> send(p, uris) }, { startActivity(Intent(this, MainActivity::class.java).setAction(MainActivity.ADD)) }) { finish() }
            }
        }
    }

    private fun send(p: Peer, uris: List<Uri>) {
        // the right to read the files belongs to this screen: it stays, out of sight, until they have been sent
        val t = Hub.send(p, L("Files", "Αρχεία")) { Storage.files(applicationContext, uris) }
        startActivity(Intent(this, MainActivity::class.java))
        moveTaskToBack(true)
        lifecycleScope.launch { while (!t.isOver) kotlinx.coroutines.delay(500); finishAndRemoveTask() }
    }
}

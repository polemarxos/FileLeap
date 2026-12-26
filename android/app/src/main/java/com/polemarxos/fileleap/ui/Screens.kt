package com.polemarxos.fileleap.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material.icons.outlined.*
import androidx.compose.material.icons.automirrored.filled.Send
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.polemarxos.fileleap.*
import com.polemarxos.fileleap.R
import com.polemarxos.fileleap.core.*
import com.polemarxos.fileleap.core.State

private fun icon(kind: String): ImageVector = if (kind == "android") Icons.Outlined.Smartphone else Icons.Outlined.DesktopWindows

data class HomeState(val devices: List<Device>, val selected: String, val rows: List<Row>, val folder: String, val note: String = "", val update: String = "", val autostart: Boolean = false)
interface HomeActions {
    fun windowsLink() {}
    fun select(id: String) {}
    fun files() {}
    fun folder() {}
    fun add() {}
    fun settings() {}
    fun remove(p: Peer) {}
    fun cancel(id: String) {}
    fun open(r: Row) {}
    fun update() {}
    fun autostart() {}
    fun autostartDone() {}
}

@Composable
fun HomeScreen(s: HomeState, a: HomeActions) {
    var removing by remember { mutableStateOf<Peer?>(null) }
    val current = s.devices.find { it.peer.id == s.selected } ?: s.devices.firstOrNull()
    LazyColumn(Modifier.fillMaxSize().background(C.Bg).safeDrawingPadding(), contentPadding = PaddingValues(16.dp, 8.dp, 16.dp, 24.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Image(painterResource(R.drawable.ic_logo), null, Modifier.size(38.dp))
                Text("FileLeap", Modifier.weight(1f).padding(start = 10.dp), style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold)
                IconButton(a::add) { Icon(Icons.Filled.Add, L("Add device", "Προσθήκη συσκευής")) }
                IconButton(a::settings) { Icon(Icons.Outlined.Settings, L("Settings", "Ρυθμίσεις")) }
            }
        }
        if (s.update != "") item { Big(s.update, a::update, Modifier.fillMaxWidth(), icon = Icons.Outlined.SystemUpdate) }
        if (s.note != "") item { Note(s.note) }
        if (s.autostart) item {
            Panel {
                Text(L("Turn on Autostart", "Ενεργοποίησε την Αυτόματη εκκίνηση"), fontWeight = FontWeight.SemiBold)
                Text(L("Xiaomi, Redmi and POCO phones close apps in the background. Turn on Autostart for FileLeap, so that files arrive while it is closed.",
                    "Τα κινητά Xiaomi, Redmi και POCO κλείνουν τις εφαρμογές στο παρασκήνιο. Ενεργοποίησε την Αυτόματη εκκίνηση για το FileLeap, ώστε να έρχονται αρχεία και όταν είναι κλειστό."), Modifier.padding(top = 4.dp, bottom = 12.dp), color = C.Muted)
                Big(L("Open Autostart", "Άνοιγμα Αυτόματης εκκίνησης"), a::autostart, Modifier.fillMaxWidth())
                TextButton(a::autostartDone, Modifier.align(Alignment.CenterHorizontally)) { Text(L("Done, don't show again", "Έγινε, να μη φαίνεται ξανά")) }
            }
        }
        if (current == null) item {
            Panel {
                Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
                    Image(painterResource(R.drawable.ic_logo), null, Modifier.size(84.dp))
                    Text(L("Connect your computer first", "Σύνδεσε πρώτα τον υπολογιστή σου"), Modifier.padding(top = 10.dp), style = MaterialTheme.typography.titleMedium, textAlign = TextAlign.Center)
                    Text(L("It's done once. After that the two find each other by themselves.", "Γίνεται μία φορά. Μετά βρίσκονται μόνα τους."), Modifier.padding(top = 4.dp, bottom = 14.dp), color = C.Muted, textAlign = TextAlign.Center)
                    Big(L("Add device", "Προσθήκη συσκευής"), a::add, Modifier.fillMaxWidth(), icon = Icons.Filled.Add)
                }
            }
            Spacer(Modifier.height(12.dp))
            GetForWindows(a::windowsLink)
        } else {
            items(s.devices, key = { it.peer.id }) { d ->
                val sel = d === current
                Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(if (sel) Color(0xFF16274D) else C.Surface).border(1.dp, if (sel) Color(0xFF3B7AF6) else C.Border, RoundedCornerShape(16.dp))
                    .clickable { a.select(d.peer.id) }.padding(start = 16.dp, top = 6.dp, bottom = 6.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    Icon(icon(d.peer.kind), null, tint = if (d.online) C.Text else C.Muted)
                    Column(Modifier.weight(1f).padding(horizontal = 14.dp)) {
                        Text(d.peer.name, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Box(Modifier.size(8.dp).clip(CircleShape).background(if (d.online) C.Green else C.Muted))
                            Text(if (d.online) L("Ready", "Έτοιμο") else L("Not found now", "Δεν βρέθηκε τώρα"), Modifier.padding(start = 6.dp), color = C.Muted, style = MaterialTheme.typography.bodySmall)
                        }
                    }
                    IconButton({ removing = d.peer }) { Icon(Icons.Filled.MoreVert, L("More", "Περισσότερα"), tint = C.Muted) }
                }
            }
            item {
                Row(Modifier.height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Big(L("Send files", "Αποστολή αρχείων"), a::files, Modifier.weight(1f).fillMaxHeight(), icon = Icons.AutoMirrored.Filled.Send)
                    Quiet(L("Send folder", "Αποστολή φακέλου"), a::folder, Modifier.weight(1f).fillMaxHeight(), icon = Icons.Outlined.Folder)
                }
            }
        }
        item { Text(L("Received files: ", "Αρχεία που λαμβάνεις: ") + s.folder, Modifier.clip(RoundedCornerShape(8.dp)).clickable(onClick = a::settings).padding(vertical = 6.dp), color = C.Muted, style = MaterialTheme.typography.bodySmall) }
        items(s.rows, key = { (if (it.outgoing) "o" else "i") + it.id }) { TransferRow(it, a) }
        if (s.rows.isEmpty() && current != null) item {
            Text(L("You can also send from any app: Share > FileLeap.", "Μπορείς να στέλνεις και από κάθε εφαρμογή: Κοινοποίηση > FileLeap."), Modifier.fillMaxWidth().padding(top = 12.dp), color = C.Muted, textAlign = TextAlign.Center)
        }
    }
    removing?.let { p ->
        AlertDialog({ removing = null }, { TextButton({ a.remove(p); removing = null }) { Text(L("Remove", "Αφαίρεση"), color = C.Red) } }, dismissButton = { TextButton({ removing = null }) { Text(L("Keep", "Να μείνει")) } },
            title = { Text(p.name) }, text = { Text(L("Remove this device? It will no longer be able to send files here.", "Αφαίρεση αυτής της συσκευής; Δεν θα μπορεί πια να στέλνει αρχεία εδώ.")) })
    }
}

@Composable
private fun TransferRow(r: Row, a: HomeActions) {
    val bad = r.state == State.Failed || r.failed > 0
    val over = r.state == State.Done || r.state == State.Failed || r.state == State.Cancelled
    val c = when { bad -> C.Red; r.state == State.Done -> C.Green; r.state == State.Reconnecting -> C.Amber; else -> C.BlueSoft }
    val canOpen = !r.outgoing && r.state == State.Done
    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(C.Surface).then(if (canOpen) Modifier.clickable { a.open(r) } else Modifier).padding(14.dp, 12.dp, 6.dp, 12.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(if (r.state == State.Done && !bad) Icons.Filled.Check else if (r.outgoing) Icons.Filled.ArrowUpward else Icons.Filled.ArrowDownward, if (r.outgoing) L("Sent", "Αποστολή") else L("Received", "Λήψη"), tint = c)
        Column(Modifier.weight(1f).padding(horizontal = 12.dp)) {
            Text(count(r.files), fontWeight = FontWeight.SemiBold, maxLines = 1)
            Text(status(r), color = if (bad) C.Red else C.Muted, style = MaterialTheme.typography.bodySmall)
            if (r.state == State.Running || r.state == State.Reconnecting)
                LinearProgressIndicator({ if (r.total > 0) (r.done.toFloat() / r.total).coerceIn(0f, 1f) else 1f }, Modifier.fillMaxWidth().padding(top = 8.dp), color = c, trackColor = C.Surface2, gapSize = 0.dp, drawStopIndicator = {})
        }
        if (!over) IconButton({ a.cancel(r.id) }) { Icon(Icons.Filled.Close, L("Cancel", "Ακύρωση"), tint = C.Muted) }
        else if (canOpen) TextButton({ a.open(r) }) { Text(L("Open", "Άνοιγμα")) } else Spacer(Modifier.width(8.dp))
    }
}

@Composable
fun WelcomeScreen(folder: String, background: Boolean, onFolder: () -> Unit, onBackground: (Boolean) -> Unit, onDone: () -> Unit) = Column(
    Modifier.fillMaxSize().background(C.Bg).safeDrawingPadding().verticalScroll(rememberScrollState()).padding(20.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
    Image(painterResource(R.drawable.ic_logo), null, Modifier.padding(top = 24.dp).size(84.dp).align(Alignment.CenterHorizontally))
    Text(L("Welcome to FileLeap", "Καλώς ήρθες στο FileLeap"), Modifier.align(Alignment.CenterHorizontally), style = MaterialTheme.typography.headlineSmall, textAlign = TextAlign.Center)
    Panel {
        Text(L("Where should received files go?", "Πού να μπαίνουν τα αρχεία που λαμβάνεις;"), fontWeight = FontWeight.SemiBold)
        Text(folder, Modifier.padding(vertical = 10.dp), color = C.BlueSoft)
        Quiet(L("Choose another folder", "Επιλογή άλλου φακέλου"), onFolder, Modifier.fillMaxWidth(), icon = Icons.Outlined.Folder)
    }
    Panel { Toggle(L("Receive files while the app is closed", "Λήψη αρχείων και με κλειστή εφαρμογή"), L("A small silent notification stays, as Android requires.", "Μένει μια μικρή αθόρυβη ειδοποίηση, όπως απαιτεί το Android."), background, onChange = onBackground) }
    Text(L("You can change both later in Settings.", "Και τα δύο αλλάζουν αργότερα από τις Ρυθμίσεις."), color = C.Muted)
    Big(L("Continue", "Συνέχεια"), onDone, Modifier.fillMaxWidth())
}

/** The page to open on the computer: short enough to type. */
fun windowsPage() = L("polemarxos.github.io/en/app/fileleap", "polemarxos.github.io/app/fileleap")

@Composable
fun GetForWindows(onLink: () -> Unit) = Panel {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Outlined.Computer, null, Modifier.size(22.dp), tint = C.BlueSoft)
        Text(L("No FileLeap on the computer yet?", "Δεν έχεις το FileLeap στον υπολογιστή;"), Modifier.padding(start = 10.dp), fontWeight = FontWeight.SemiBold)
    }
    Text(L("Open this page in the computer's browser and download it for Windows:", "Άνοιξε αυτή τη σελίδα στον browser του υπολογιστή και κατέβασέ το για Windows:"), Modifier.padding(top = 6.dp), color = C.Muted)
    SelectionContainer(Modifier.padding(vertical = 10.dp)) { Text(windowsPage(), color = C.BlueSoft, fontWeight = FontWeight.SemiBold) }
    Quiet(L("Share the link", "Αποστολή του συνδέσμου"), onLink, Modifier.fillMaxWidth(), Icons.Outlined.Share)
}

@Composable
fun AddScreen(nearby: List<Nearby>, status: String, failed: Boolean, busy: Boolean, onScan: () -> Unit, onPick: (Nearby) -> Unit, onLink: () -> Unit, onBack: () -> Unit) = Column(Modifier.fillMaxSize().background(C.Bg).navigationBarsPadding()) {
    TopBar(L("Add device", "Προσθήκη συσκευής"), onBack)
    Column(Modifier.verticalScroll(rememberScrollState()).padding(16.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        if (status != "") Note(status, if (failed) C.Red else C.BlueSoft)
        Panel {
            Text(L("Computer with Windows", "Υπολογιστής με Windows"), fontWeight = FontWeight.SemiBold)
            Text(L("Open FileLeap on the computer, choose Add device and scan the QR code it shows.", "Άνοιξε το FileLeap στον υπολογιστή, διάλεξε Προσθήκη συσκευής και σκάναρε το QR που δείχνει."), Modifier.padding(top = 4.dp, bottom = 12.dp), color = C.Muted)
            Big(L("Scan QR code", "Σάρωση QR"), onScan, Modifier.fillMaxWidth(), !busy, Icons.Filled.QrCodeScanner)
        }
        GetForWindows(onLink)
        Panel {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(L("Nearby devices", "Συσκευές κοντά"), Modifier.weight(1f), fontWeight = FontWeight.SemiBold)
                CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
            }
            if (nearby.isEmpty()) Text(L("For another phone, or without a camera: open Add device there too. Both must be on the same Wi-Fi, or one on the other's hotspot.",
                "Για άλλο κινητό, ή χωρίς κάμερα: άνοιξε και εκεί την Προσθήκη συσκευής. Πρέπει να είναι στο ίδιο Wi-Fi ή η μία στο hotspot της άλλης."), Modifier.padding(top = 6.dp), color = C.Muted)
            for (n in nearby) Quiet(n.name, { onPick(n) }, Modifier.fillMaxWidth().padding(top = 10.dp), icon(n.kind), !busy)
        }
    }
}

@Composable
fun QuestionDialog(q: Question) = AlertDialog({}, {
    Big(if (q.code != "") L("Yes, the same", "Ναι, ο ίδιος") else L("Receive", "Λήψη"), { q.answer(true) })
}, dismissButton = { TextButton({ q.answer(false) }, Modifier.heightIn(min = 50.dp)) { Text(if (q.code != "") L("No", "Όχι") else L("Decline", "Άρνηση")) } }, containerColor = C.Surface,
    title = { Text(if (q.code != "") L("Is it the same code?", "Είναι ο ίδιος κωδικός;") else L("Receive files?", "Λήψη αρχείων;")) },
    text = {
        Column {
            if (q.code != "") {
                Text(L("Look at the screen of ${q.name}. If it shows exactly this code, the two devices will be connected.", "Κοίτα την οθόνη: ${q.name}. Αν δείχνει ακριβώς αυτόν τον κωδικό, οι δύο συσκευές θα συνδεθούν."))
                Text(q.code, Modifier.fillMaxWidth().padding(vertical = 14.dp), fontSize = 34.sp, fontWeight = FontWeight.SemiBold, color = C.BlueSoft, textAlign = TextAlign.Center)
                Text(L("If the codes differ, or you didn't start this, choose No.", "Αν οι κωδικοί διαφέρουν ή δεν το ξεκίνησες εσύ, διάλεξε Όχι."), color = C.Muted)
            } else {
                Text(q.name + L(" wants to send you:", " θέλει να σου στείλει:"))
                Text(q.title + (if (q.files > 1) L(" and more, ${q.files} files", " και άλλα, ${q.files} αρχεία") else "") + "  (" + Names.size(q.bytes) + ")", Modifier.padding(top = 8.dp), fontWeight = FontWeight.SemiBold)
            }
        }
    })

data class SettingsState(val name: String, val folder: String, val ownFolder: Boolean, val background: Boolean, val ask: Boolean, val updates: Boolean, val language: String, val version: String, val xiaomi: Boolean = false)
interface SettingsActions {
    fun name(v: String) {}
    fun folder() {}
    fun downloads() {}
    fun background(v: Boolean) {}
    fun ask(v: Boolean) {}
    fun updates(v: Boolean) {}
    fun language(v: String) {}
    fun battery() {}
    fun autostart() {}
    fun log() {}
    fun site() {}
    fun back() {}
}

@Composable
fun SettingsScreen(s: SettingsState, a: SettingsActions) = Column(Modifier.fillMaxSize().background(C.Bg).navigationBarsPadding().imePadding()) {
    TopBar(L("Settings", "Ρυθμίσεις"), a::back)
    Column(Modifier.verticalScroll(rememberScrollState()).padding(16.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        Panel {
            Text(L("Received files go to", "Τα αρχεία που λαμβάνεις μπαίνουν στον φάκελο"), fontWeight = FontWeight.SemiBold)
            Text(s.folder, Modifier.padding(vertical = 10.dp), color = C.BlueSoft)
            Quiet(L("Choose another folder", "Επιλογή άλλου φακέλου"), a::folder, Modifier.fillMaxWidth(), icon = Icons.Outlined.Folder)
            if (s.ownFolder) TextButton(a::downloads, Modifier.align(Alignment.CenterHorizontally)) { Text(L("Back to Downloads / FileLeap", "Πίσω στις Λήψεις / FileLeap")) }
        }
        Panel {
            Toggle(L("Receive files while the app is closed", "Λήψη αρχείων και με κλειστή εφαρμογή"), L("A small silent notification stays, as Android requires.", "Μένει μια μικρή αθόρυβη ειδοποίηση, όπως απαιτεί το Android."), s.background, onChange = a::background)
            if (s.background) {
                Text(L("If the computer can't find the phone when its screen is off, let FileLeap run without battery limits.", "Αν ο υπολογιστής δεν βρίσκει το κινητό με σβηστή οθόνη, άφησε το FileLeap χωρίς περιορισμούς μπαταρίας."), color = C.Muted, style = MaterialTheme.typography.bodySmall)
                if (s.xiaomi) TextButton(a::autostart) { Text(L("Autostart (Xiaomi)", "Αυτόματη εκκίνηση (Xiaomi)")) }
                TextButton(a::battery) { Text(L("Battery and app settings", "Μπαταρία και ρυθμίσεις εφαρμογής")) }
            }
            Toggle(L("Ask me before receiving files", "Να ρωτά πριν λάβει αρχεία"), null, s.ask, onChange = a::ask)
            Toggle(L("Look for new versions", "Έλεγχος για νέες εκδόσεις"), null, s.updates, onChange = a::updates)
        }
        Panel {
            var t by remember { mutableStateOf(s.name) }
            OutlinedTextField(t, { t = it.take(40); a.name(t) }, Modifier.fillMaxWidth(), label = { Text(L("Name of this phone, as others see it", "Όνομα του κινητού, όπως το βλέπουν οι άλλοι")) }, singleLine = true, colors = fieldColors())
            Text(L("Language", "Γλώσσα"), Modifier.padding(top = 14.dp, bottom = 6.dp))
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                listOf("" to L("Phone's", "Κινητού"), "en" to "English", "el" to "Ελληνικά").forEachIndexed { i, (v, name) ->
                    SegmentedButton(s.language == v, { a.language(v) }, SegmentedButtonDefaults.itemShape(i, 3), icon = {}) { Text(name, maxLines = 1, overflow = TextOverflow.Ellipsis) }
                }
            }
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            TextButton(a::site) { Text("FileLeap ${s.version}  ·  GitHub") }
            TextButton(a::log) { Text(L("Error log", "Αρχείο σφαλμάτων")) }
        }
    }
}

@Composable
fun PickScreen(devices: List<Device>, what: String, onPick: (Peer) -> Unit, onAdd: () -> Unit, onClose: () -> Unit) = Column(Modifier.fillMaxSize().background(C.Bg).navigationBarsPadding()) {
    TopBar(L("Send to", "Αποστολή σε"), onClose)
    Column(Modifier.verticalScroll(rememberScrollState()).padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(what, color = C.Muted, maxLines = 2, overflow = TextOverflow.Ellipsis)
        for (d in devices.sortedByDescending { it.online }) Quiet(d.peer.name + if (d.online) "" else L("  (not found now)", "  (δεν βρέθηκε τώρα)"), { onPick(d.peer) }, Modifier.fillMaxWidth(), icon(d.peer.kind))
        if (devices.isEmpty()) {
            Text(L("There is no connected device yet.", "Δεν υπάρχει ακόμα συνδεδεμένη συσκευή."))
            Big(L("Add device", "Προσθήκη συσκευής"), onAdd, Modifier.fillMaxWidth(), icon = Icons.Filled.Add)
        }
    }
}

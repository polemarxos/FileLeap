package com.polemarxos.fileleap

import android.app.Application
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import com.polemarxos.fileleap.core.*
import com.polemarxos.fileleap.core.State
import kotlinx.coroutines.flow.MutableStateFlow
import java.io.File
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/** One transfer as the screen shows it. */
data class Row(val id: String, val outgoing: Boolean, val device: String, val title: String, val files: Int, val failed: Int, val total: Long, val done: Long, val speed: Double, val state: State, val error: String, val result: String)
data class Device(val peer: Peer, val online: Boolean)

/** Something only the user can answer; [code] is empty for "receive these files?". */
class Question(val name: String, val code: String, val title: String = "", val files: Int = 0, val bytes: Long = 0) {
    private val latch = CountDownLatch(1)
    @Volatile var yes = false; private set
    fun answer(v: Boolean) { yes = v; latch.countDown() }
    fun wait(stop: Stop): Boolean { while (!latch.await(200, TimeUnit.MILLISECONDS)) if (stop.isSet) return false; return yes }
}

/** The engine and everything the screens show. One per process. */
object Hub : Questions, Node.Listener {
    lateinit var app: Application
    lateinit var prefs: Prefs
    lateinit var lan: PhoneLan
    lateinit var node: Node
    private val main = Handler(Looper.getMainLooper())
    private val transfers = ArrayList<Transfer>()

    val devices = MutableStateFlow(emptyList<Device>())
    val nearby = MutableStateFlow(emptyList<Nearby>())
    val rows = MutableStateFlow(emptyList<Row>())
    val question = MutableStateFlow<Question?>(null)
    /** Bumped when a new device is connected. */
    val paired = MutableStateFlow<Peer?>(null)
    val settingsChanged = MutableStateFlow(0)

    fun start(a: Application) {
        app = a
        prefs = Prefs(a)
        Lang.use(prefs.language)
        Log.open(File(a.filesDir, "log.txt"))
        Storage.sweep(a, prefs)
        lan = PhoneLan(a) { if (::node.isInitialized) node.networkChanged(); settingsChanged.value++ }
        node = Node(DeviceKey.load(), prefs, this, lan, { Storage.incoming(a, prefs) }, log = Log::write)
        node.listener = this
        node.start()
        peersChanged()
    }

    val isBusy get() = synchronized(transfers) { transfers.any { !it.isOver } }

    override fun peersChanged() { devices.value = prefs.peers.map { Device(it, node.isOnline(it)) } }
    override fun nearbyChanged() { nearby.value = node.nearby() }
    override fun paired(p: Peer) { paired.value = p }
    override fun transferAdded(t: Transfer) {
        synchronized(transfers) { transfers.add(0, t); while (transfers.size > 100 && transfers.last().isOver) transfers.removeAt(transfers.size - 1) }
        transferChanged(t)
        main.post { TransferService.update(app) }
    }
    override fun transferChanged(t: Transfer) {
        rows.value = synchronized(transfers) { transfers.map { Row(it.id, it.outgoing, it.peer.name, it.title, it.files, it.filesFailed, it.total, it.done, it.speed, it.state, it.error, it.result) } }
        main.post { TransferService.update(app); if (t.isOver) Notes.over(app, t) }
    }

    fun cancel(id: String) = synchronized(transfers) { transfers.find { it.id == id } }?.cancel()
    fun send(p: Peer, title: String, read: () -> List<Item>) = node.send(p, title, read)

    override fun sameCode(name: String, code: String, stop: Stop) = ask(Question(name, code), stop)
    override fun receive(name: String, title: String, files: Int, bytes: Long, stop: Stop) = ask(Question(name, "", title, files, bytes), stop)
    private val one = Any()
    private fun ask(q: Question, stop: Stop): Boolean = synchronized(one) {
        if (stop.isSet) return false
        question.value = q
        if (q.code == "" && !App.visible) Notes.ask(app, q)
        try { q.wait(stop) } finally { question.value = null; Notes.cancelAsk(app) }
    }
}

class App : Application() {
    companion object {
        @Volatile var visible = false; private set
        private var shown = 0
        private var multicast: WifiManager.MulticastLock? = null
        fun onStart(c: Context) {
            if (shown++ > 0) return
            visible = true
            // hears the calls of other devices to the whole network, only while the app is on the screen
            multicast = (multicast ?: c.applicationContext.getSystemService(WifiManager::class.java)?.createMulticastLock("fileleap")?.apply { setReferenceCounted(false) })?.apply { acquire() }
            Hub.node.watching = true
            TransferService.update(c)
        }
        fun onStop(c: Context) {
            if (--shown > 0) return
            visible = false
            multicast?.release()
            Hub.node.watching = false
            Hub.node.visible = false
            TransferService.update(c)
        }
    }

    override fun onCreate() {
        super.onCreate()
        val old = Thread.getDefaultUncaughtExceptionHandler()
        Hub.start(this)
        Notes.channels(this)
        Thread.setDefaultUncaughtExceptionHandler { t, e -> Log.write("Crash: " + e.stackTraceToString().take(3000)); old?.uncaughtException(t, e) }
    }
}

/** How many files: names of files are not shown in the list or in notifications. */
fun count(files: Int) = when (files) { 0 -> L("Files", "Αρχεία"); 1 -> L("1 file", "1 αρχείο"); else -> L("$files files", "$files αρχεία") }

fun status(r: Row): String = when (r.state) {
    State.Connecting -> L("Looking for ", "Αναζήτηση: ") + r.device + "..."
    State.Asking -> L("Waiting for ", "Αναμονή απάντησης: ") + r.device + "..."
    State.Reconnecting -> L("Connection lost. It continues by itself when the Wi-Fi is back.", "Χάθηκε η σύνδεση. Συνεχίζει μόνο του όταν επανέλθει το Wi-Fi.")
    State.Running -> Names.size(r.done) + L(" of ", " από ") + Names.size(r.total) + if (r.speed > 1000) "  ·  " + Names.size(r.speed.toLong()) + "/s" else ""
    State.Done -> (if (r.outgoing) L("Sent to ", "Στάλθηκε: ") else L("Received from ", "Ήρθε από: ")) + r.device + "  ·  " + Names.size(r.total) + if (r.failed > 0) "  ·  " + r.failed + L(" could not be read", " δεν διαβάστηκαν") else ""
    State.Cancelled -> L("Cancelled", "Ακυρώθηκε")
    State.Failed -> explain(r.error)
}

object Notes {
    private fun nm(c: Context) = c.getSystemService(NotificationManager::class.java)
    const val SERVICE = 1
    private const val ASK = 2

    fun channels(c: Context) = nm(c).createNotificationChannels(listOf(
        NotificationChannel("ready", L("Ready to receive", "Έτοιμο για λήψη"), NotificationManager.IMPORTANCE_MIN),
        NotificationChannel("running", L("Transfers in progress", "Μεταφορές σε εξέλιξη"), NotificationManager.IMPORTANCE_LOW),
        NotificationChannel("done", L("Finished transfers", "Ολοκληρωμένες μεταφορές"), NotificationManager.IMPORTANCE_DEFAULT),
        NotificationChannel("ask", L("Questions before receiving", "Ερωτήσεις πριν τη λήψη"), NotificationManager.IMPORTANCE_HIGH)))

    private fun openApp(c: Context) = PendingIntent.getActivity(c, 0, Intent(c, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
    private fun action(c: Context, what: String, code: Int) = PendingIntent.getBroadcast(c, code, Intent(c, ActionReceiver::class.java).setAction(what), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    private fun base(c: Context, channel: String) = Notification.Builder(c, channel).setSmallIcon(R.drawable.ic_mono).setColor(0xFF2563EB.toInt()).setContentIntent(openApp(c))

    fun service(c: Context): Notification {
        val now = Hub.rows.value.filter { it.state !in setOf(State.Done, State.Failed, State.Cancelled) }
        if (now.isEmpty()) return base(c, "ready").setContentTitle(L("Ready to receive files", "Έτοιμο να λάβει αρχεία")).setOngoing(true).setShowWhen(false).build()
        val r = now.first()
        val total = now.sumOf { it.total }
        return base(c, "running").setContentTitle(if (now.size == 1) count(r.files) else L("${now.size} transfers", "${now.size} μεταφορές")).setContentText(status(r)).setOngoing(true).setOnlyAlertOnce(true).setShowWhen(false)
            .setProgress(1000, if (total > 0) (now.sumOf { it.done } * 1000 / total).toInt() else 0, r.state != State.Running)
            .addAction(Notification.Action.Builder(null, L("Cancel", "Ακύρωση"), action(c, "cancel", 1)).build()).build()
    }

    fun over(c: Context, t: Transfer) {
        val r = Hub.rows.value.find { it.id == t.id } ?: return
        if (App.visible || r.state == State.Cancelled) return
        nm(c).notify(r.id, 3, base(c, "done").setContentTitle(count(r.files)).setContentText(status(r)).setStyle(Notification.BigTextStyle().bigText(status(r))).setAutoCancel(true).build())
    }

    fun ask(c: Context, q: Question) = nm(c).notify(ASK, base(c, "ask").setContentTitle(q.name + L(" wants to send files", " θέλει να στείλει αρχεία"))
        .setContentText(q.title + (if (q.files > 1) L(" and more, ${q.files} files", " και άλλα, ${q.files} αρχεία") else "") + "  (" + Names.size(q.bytes) + ")").setTimeoutAfter(120_000)
        .addAction(Notification.Action.Builder(null, L("Decline", "Άρνηση"), action(c, "no", 2)).build())
        .addAction(Notification.Action.Builder(null, L("Receive", "Λήψη"), action(c, "yes", 3)).build()).build())
    fun cancelAsk(c: Context) = nm(c).cancel(ASK)
}

class ActionReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        when (i.action) {
            "yes", "no" -> Hub.question.value?.takeIf { it.code == "" }?.answer(i.action == "yes")
            "cancel" -> Hub.rows.value.filter { it.state !in setOf(State.Done, State.Failed, State.Cancelled) }.forEach { Hub.cancel(it.id) }
        }
    }
}

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) { if (i.action == Intent.ACTION_BOOT_COMPLETED || i.action == Intent.ACTION_MY_PACKAGE_REPLACED) TransferService.update(c, true) }
}

/** Keeps FileLeap alive while files are on their way, and while it waits for files if the user wants that. */
class TransferService : Service() {
    private var wake: PowerManager.WakeLock? = null
    private var wifi: WifiManager.WifiLock? = null

    override fun onBind(i: Intent?): IBinder? = null
    override fun onStartCommand(i: Intent?, flags: Int, id: Int): Int { here = this; show(); if (!wanted()) stopSelf(); return if (Hub.prefs.background) START_STICKY else START_NOT_STICKY }

    private fun show() {
        try { startForeground(Notes.SERVICE, Notes.service(this), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE) } catch (e: Exception) { Log.write("The service can't stay: $e"); stopSelf(); return }
        if (Hub.isBusy) {
            if (wake == null) {
                wake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "fileleap:transfer").apply { setReferenceCounted(false); acquire(6 * 3600_000L) }
                @Suppress("DEPRECATION") val mode = WifiManager.WIFI_MODE_FULL_HIGH_PERF
                wifi = applicationContext.getSystemService(WifiManager::class.java)?.createWifiLock(mode, "fileleap:transfer")?.apply { setReferenceCounted(false); acquire() }
            }
        } else release()
    }
    private fun release() { wake?.release(); wake = null; wifi?.release(); wifi = null }
    override fun onDestroy() { release(); if (here === this) here = null; super.onDestroy() }

    companion object {
        private var here: TransferService? = null
        private fun wanted() = Hub.isBusy || (Hub.prefs.background && Hub.prefs.peers.isNotEmpty())

        /** Called on the main thread whenever something changes. */
        fun update(c: Context, boot: Boolean = false) {
            val s = here
            if (!wanted()) { s?.stopSelf(); return }
            if (s != null) { s.show(); return }
            if (!App.visible && !boot) return          // Android allows starting it only from the screen (or after a restart)
            try { c.startForegroundService(Intent(c, TransferService::class.java)) } catch (e: Exception) { Log.write("The service didn't start: $e") }
        }
    }
}

fun openResult(c: Context, result: String) {
    val i = if (result != "") {
        val u = Uri.parse(result)
        Intent(Intent.ACTION_VIEW).setDataAndType(u, c.contentResolver.getType(u)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
    } else if (Hub.prefs.folder != "") {
        val t = Uri.parse(Hub.prefs.folder)
        Intent(Intent.ACTION_VIEW).setDataAndType(android.provider.DocumentsContract.buildDocumentUriUsingTree(t, android.provider.DocumentsContract.getTreeDocumentId(t)), android.provider.DocumentsContract.Document.MIME_TYPE_DIR)
    } else Intent(android.app.DownloadManager.ACTION_VIEW_DOWNLOADS)
    try { c.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (e: Exception) {
        android.widget.Toast.makeText(c, L("No app can open this. You'll find it in: ", "Καμία εφαρμογή δεν το ανοίγει. Θα το βρεις εδώ: ") + Storage.label(Hub.prefs), android.widget.Toast.LENGTH_LONG).show()
    }
}

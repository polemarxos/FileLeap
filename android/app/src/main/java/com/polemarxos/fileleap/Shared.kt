package com.polemarxos.fileleap

import android.content.Context
import android.os.Build
import android.provider.Settings.Global
import com.polemarxos.fileleap.core.*
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

object Lang { @Volatile var greek = false
    fun use(language: String) { greek = if (language == "") Locale.getDefault().language == "el" else language == "el" } }

/** English or Greek text. */
fun L(en: String, el: String) = if (Lang.greek) el else en

/** An error code in words for the user. */
fun explain(code: String): String = when (code) {
    "offline" -> L("The other device didn't answer. Open FileLeap there, and check that both are on the same Wi-Fi.", "Η άλλη συσκευή δεν απάντησε. Άνοιξε εκεί το FileLeap και έλεγξε ότι είστε στο ίδιο Wi-Fi.")
    "lost" -> L("The connection was lost and didn't come back.", "Η σύνδεση χάθηκε και δεν επανήλθε.")
    "identity" -> L("A different device answered, so the connection was stopped for your safety.", "Απάντησε άλλη συσκευή, οπότε η σύνδεση σταμάτησε για την ασφάλειά σου.")
    "unpaired" -> L("The other device no longer has this one in its list. Connect them again with Add device.", "Η άλλη συσκευή δεν έχει πια αυτή στη λίστα της. Σύνδεσέ τες ξανά από την Προσθήκη συσκευής.")
    "refused" -> L("The other side declined.", "Η άλλη πλευρά αρνήθηκε.")
    "space" -> L("There isn't enough free space there.", "Δεν υπάρχει αρκετός ελεύθερος χώρος εκεί.")
    "folder" -> L("The folder for received files can't be used. Choose another one in Settings.", "Ο φάκελος για τα αρχεία που λαμβάνεις δεν μπορεί να χρησιμοποιηθεί. Διάλεξε άλλον στις Ρυθμίσεις.")
    "theirfolder" -> L("The other device can't write to the folder it saves in.", "Η άλλη συσκευή δεν μπορεί να γράψει στον φάκελο αποθήκευσής της.")
    "closed" -> L("Open Add device on the other device too, and try again.", "Άνοιξε την Προσθήκη συσκευής και στην άλλη συσκευή και δοκίμασε ξανά.")
    "token" -> L("This QR code is not a valid FileLeap code. Scan the one that shows now.", "Αυτό το QR δεν είναι έγκυρος κωδικός FileLeap. Σκάναρε αυτόν που φαίνεται τώρα.")
    "busy" -> L("The other device is busy with another request.", "Η άλλη συσκευή είναι απασχολημένη με άλλο αίτημα.")
    "version" -> L("The two devices have versions of FileLeap that don't match. Update both.", "Οι δύο συσκευές έχουν εκδόσεις του FileLeap που δεν ταιριάζουν. Ενημέρωσέ τες και τις δύο.")
    "nofiles" -> L("There was nothing that could be read.", "Δεν υπήρχε τίποτα που να διαβάζεται.")
    "toomany" -> L("Too many files at once. Send them in parts.", "Πάρα πολλά αρχεία μαζί. Στείλε τα σε μέρη.")
    "cancel" -> L("Cancelled", "Ακυρώθηκε")
    else -> L("Something went wrong with the connection.", "Κάτι πήγε στραβά με τη σύνδεση.")
}

/** Settings on this phone. */
class Prefs(private val c: Context) : Settings {
    private val p = c.getSharedPreferences("settings", Context.MODE_PRIVATE)
    private fun put(k: String, v: String) = p.edit().putString(k, v).apply()
    private fun put(k: String, v: Boolean) = p.edit().putBoolean(k, v).apply()

    override var name: String
        get() = p.getString("name", null) ?: Names.deviceName((try { Global.getString(c.contentResolver, Global.DEVICE_NAME) } catch (_: SecurityException) { null }) ?: Build.MODEL ?: "Android")
        set(v) = put("name", Names.deviceName(v))
    override var askBefore: Boolean get() = p.getBoolean("ask", false); set(v) = put("ask", v)
    var language: String get() = p.getString("lang", "")!!; set(v) = put("lang", v)
    /** The chosen folder (a document tree), or empty = Downloads/FileLeap. */
    var folder: String get() = p.getString("folder", "")!!; set(v) = put("folder", v)
    /** The user has seen the first screen. */
    var welcomed: Boolean get() = p.getBoolean("welcomed", false); set(v) = put("welcomed", v)
    /** Files can come while the app is closed. */
    var background: Boolean get() = p.getBoolean("background", true); set(v) = put("background", v)
    /** The user has seen the Autostart card (Xiaomi). */
    var autostartSeen: Boolean get() = p.getBoolean("autostart", false); set(v) = put("autostart", v)
    var checkUpdates: Boolean get() = p.getBoolean("updates", true); set(v) = put("updates", v)
    var lastCheck: Long get() = p.getLong("lastCheck", 0); set(v) = p.edit().putLong("lastCheck", v).apply()
    /** Unfinished file in the chosen folder, removed after a crash. */
    var leftover: String get() = p.getString("leftover", "")!!; set(v) { p.edit().putString("leftover", v).commit() }

    override var peers: List<Peer> = read()
        @Synchronized set(v) {
            field = v
            val a = JSONArray()
            for (x in v) a.put(JSONObject().put("id", x.id).put("name", x.name).put("kind", x.kind).put("ip", x.ip).put("port", x.port))
            p.edit().putString("peers", a.toString()).commit()
        }

    private fun read(): List<Peer> = try {
        val a = JSONArray(p.getString("peers", "[]"))
        List(a.length()) { a.getJSONObject(it) }.map { Peer(J.str(it, "id"), J.str(it, "name"), J.str(it, "kind"), J.str(it, "ip"), J.num(it, "port").toInt()) }.filter { it.id.length == 64 }
    } catch (e: org.json.JSONException) { emptyList() }
}

/** Last 500 lines, for "Error log" in Settings. Never holds keys or codes. */
object Log {
    private val lines = ArrayDeque<String>()
    private var file: File? = null
    fun open(f: File) { file = f; try { if (f.exists()) synchronized(lines) { lines.addAll(f.readLines().takeLast(500)) } } catch (_: java.io.IOException) {} }
    fun write(s: String) = synchronized(lines) {
        lines.addLast(SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.ROOT).format(Date()) + "  " + s.replace('\n', ' ').take(400))
        while (lines.size > 500) lines.removeFirst()
        try { file?.writeText(lines.joinToString("\n")) } catch (_: java.io.IOException) {}
    }
    fun text() = synchronized(lines) { lines.joinToString("\n") }
}

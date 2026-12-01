package uwu.realness.gitveu.audio

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

/**
 * Built-in curated AutoEQ catalog (Wavelet GraphicEQ curves ready for EqTransferCodec)
 * plus optional online search/fetch directly from jaakkopasanen/AutoEq on GitHub.
 */
object AutoEqCatalog {

    private const val AUTOEQ_INDEX_URL =
        "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/master/results/INDEX.md"
    private const val AUTOEQ_RESULTS_BASE =
        "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/master/results/"

    data class Entry(
        val name: String,
        val source: String,
        val graphicEq: String? = null,
        val repoRelPath: String? = null
    ) {
        val isBuiltIn: Boolean get() = graphicEq != null
    }

    @Volatile
    private var cachedOnlineEntries: List<Entry>? = null

    val builtInEntries: List<Entry> = listOf(
        Entry(
            name = "Harman In-Ear 2019 (Target)",
            source = "Reference Target",
            graphicEq = "GraphicEQ: 20 -1.5; 31 0.0; 62 1.8; 125 0.5; 250 -1.0; 500 -0.5; 1000 0.0; 2000 2.0; 4000 3.0; 8000 1.5; 16000 0.0"
        ),
        Entry(
            name = "Harman Over-Ear 2018 (Target)",
            source = "Reference Target",
            graphicEq = "GraphicEQ: 20 1.0; 31 2.5; 62 2.0; 125 0.5; 250 -0.8; 500 0.0; 1000 0.5; 2000 1.5; 4000 2.0; 8000 0.5; 16000 -1.0"
        ),
        Entry(
            name = "Apple AirPods Pro 2 (ANC)",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 -0.8; 31 0.4; 62 0.2; 125 -0.9; 250 -1.4; 500 -0.6; 1000 0.9; 2000 1.6; 4000 2.4; 8000 1.4; 16000 2.0"
        ),
        Entry(
            name = "Apple AirPods 3 / 4",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 4.5; 31 3.8; 62 2.0; 125 -0.8; 250 -1.6; 500 -0.5; 1000 0.6; 2000 1.4; 4000 2.0; 8000 1.2; 16000 2.5"
        ),
        Entry(
            name = "Sony WF-1000XM5",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -1.2; 31 -1.0; 62 -1.4; 125 -2.2; 250 -1.2; 500 0.4; 1000 1.4; 2000 2.6; 4000 3.2; 8000 1.8; 16000 2.0"
        ),
        Entry(
            name = "Sony WF-1000XM4",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 0.5; 31 -0.5; 62 -1.6; 125 -2.6; 250 -1.5; 500 0.2; 1000 1.6; 2000 2.8; 4000 3.5; 8000 2.4; 16000 3.0"
        ),
        Entry(
            name = "Sony WH-1000XM5",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 -2.5; 31 -3.0; 62 -3.6; 125 -3.4; 250 -2.0; 500 0.5; 1000 1.4; 2000 2.2; 4000 3.4; 8000 1.0; 16000 1.8"
        ),
        Entry(
            name = "Sony WH-1000XM4",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 -2.0; 31 -3.2; 62 -4.0; 125 -3.8; 250 -2.5; 500 0.4; 1000 1.5; 2000 2.0; 4000 3.6; 8000 1.2; 16000 2.0"
        ),
        Entry(
            name = "Sony LinkBuds S",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 0.0; 31 -0.6; 62 -1.4; 125 -1.8; 250 -1.0; 500 0.2; 1000 1.0; 2000 2.0; 4000 2.5; 8000 1.0; 16000 1.5"
        ),
        Entry(
            name = "Samsung Galaxy Buds2 Pro",
            source = "AutoEq / Crinacle",
            graphicEq = "GraphicEQ: 20 0.2; 31 -0.2; 62 -0.6; 125 -1.0; 250 -0.5; 500 0.4; 1000 0.6; 2000 0.2; 4000 -1.2; 8000 -1.5; 16000 0.5"
        ),
        Entry(
            name = "Samsung Galaxy Buds Pro",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 0.0; 31 -0.6; 62 -1.5; 125 -2.0; 250 -1.0; 500 0.5; 1000 0.4; 2000 -0.8; 4000 -0.5; 8000 -1.0; 16000 1.2"
        ),
        Entry(
            name = "Samsung Galaxy Buds FE",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.8; 31 -1.2; 62 -1.6; 125 -1.4; 250 -0.8; 500 0.2; 1000 0.8; 2000 1.2; 4000 1.8; 8000 0.6; 16000 1.4"
        ),
        Entry(
            name = "Samsung Galaxy Buds3 Pro",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.4; 31 -0.8; 62 -1.2; 125 -1.2; 250 -0.6; 500 0.2; 1000 0.6; 2000 0.8; 4000 -0.6; 8000 -0.4; 16000 0.8"
        ),
        Entry(
            name = "Nothing Ear (2024)",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.6; 31 -1.2; 62 -1.8; 125 -1.6; 250 -0.8; 500 0.6; 1000 1.2; 2000 1.6; 4000 2.0; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "Nothing Ear (2)",
            source = "AutoEq / Crinacle",
            graphicEq = "GraphicEQ: 20 -0.4; 31 -1.0; 62 -1.6; 125 -1.8; 250 -1.0; 500 0.5; 1000 1.0; 2000 0.8; 4000 2.4; 8000 0.2; 16000 1.4"
        ),
        Entry(
            name = "Nothing Ear (a)",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -1.2; 31 -1.8; 62 -2.4; 125 -2.0; 250 -1.0; 500 0.6; 1000 1.2; 2000 1.8; 4000 2.2; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "realme Buds Air 5 Pro / 6 Pro",
            source = "Curated Harman Match",
            graphicEq = "GraphicEQ: 62 -1.5; 250 -1.2; 1000 0.8; 4000 1.8; 8000 0.6; 16000 1.0"
        ),
        Entry(
            name = "realme Buds T300",
            source = "Curated Harman Match",
            graphicEq = "GraphicEQ: 62 -2.0; 250 -1.4; 1000 1.0; 4000 2.2; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "OnePlus Buds Pro 2",
            source = "AutoEq / Crinacle",
            graphicEq = "GraphicEQ: 20 -1.5; 31 -2.0; 62 -2.4; 125 -2.2; 250 -1.2; 500 0.6; 1000 1.0; 2000 1.2; 4000 2.2; 8000 0.4; 16000 1.0"
        ),
        Entry(
            name = "OnePlus Buds Pro 3",
            source = "Curated Harman Match",
            graphicEq = "GraphicEQ: 62 -1.8; 250 -1.0; 1000 0.8; 4000 1.6; 8000 0.4; 16000 0.8"
        ),
        Entry(
            name = "HUAWEI FreeBuds Pro 2 / 3",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.4; 31 -0.8; 62 -1.4; 125 -1.6; 250 -0.8; 500 0.4; 1000 0.8; 2000 1.4; 4000 2.0; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "HUAWEI FreeBuds 5i",
            source = "Curated Harman Match",
            graphicEq = "GraphicEQ: 31 -1.0; 62 -1.5; 125 -1.5; 250 -0.8; 500 0.5; 1000 1.0; 2000 1.4; 4000 2.0; 8000 0.8; 16000 1.0"
        ),
        Entry(
            name = "Google Pixel Buds Pro",
            source = "AutoEq / Crinacle",
            graphicEq = "GraphicEQ: 20 -0.4; 31 -0.8; 62 -1.2; 125 -1.0; 250 -0.4; 500 0.6; 1000 1.2; 2000 2.4; 4000 3.2; 8000 1.0; 16000 1.6"
        ),
        Entry(
            name = "Anker Soundcore Liberty 4 NC",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -2.0; 31 -2.4; 62 -2.6; 125 -2.2; 250 -1.2; 500 0.6; 1000 1.2; 2000 1.8; 4000 2.2; 8000 0.2; 16000 0.8"
        ),
        Entry(
            name = "Anker Soundcore Space A40",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.6; 31 -1.0; 62 -1.4; 125 -1.2; 250 -0.6; 500 0.4; 1000 1.4; 2000 2.6; 4000 3.0; 8000 1.2; 16000 1.8"
        ),
        Entry(
            name = "Anker Soundcore Life Q30",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 -1.5; 31 -2.4; 62 -3.4; 125 -3.6; 250 -2.0; 500 0.4; 1000 1.2; 2000 2.2; 4000 2.8; 8000 0.6; 16000 1.5"
        ),
        Entry(
            name = "Sennheiser Momentum 4 Wireless",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 -1.0; 31 -1.8; 62 -2.6; 125 -2.4; 250 -1.2; 500 0.4; 1000 0.8; 2000 1.2; 4000 2.0; 8000 0.4; 16000 1.0"
        ),
        Entry(
            name = "Sennheiser Momentum True Wireless 3",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.6; 31 -1.2; 62 -1.6; 125 -1.4; 250 -0.6; 500 0.5; 1000 1.0; 2000 1.8; 4000 2.4; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "Bose QuietComfort Ultra Headphones",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.8; 31 -1.4; 62 -1.8; 125 -1.6; 250 -0.8; 500 0.6; 1000 1.0; 2000 1.6; 4000 2.4; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "JBL Tour Pro 2 / Live Pro 2",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.8; 31 -1.2; 62 -1.6; 125 -1.4; 250 -0.8; 500 0.4; 1000 0.8; 2000 1.4; 4000 2.0; 8000 0.6; 16000 1.0"
        ),
        Entry(
            name = "Marshall Motif II ANC",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -1.2; 31 -1.8; 62 -2.2; 125 -1.8; 250 -1.0; 500 0.5; 1000 1.2; 2000 2.0; 4000 2.4; 8000 0.6; 16000 1.2"
        ),
        Entry(
            name = "Marshall Major IV",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 1.0; 31 0.0; 62 -1.5; 125 -2.2; 250 -1.4; 500 0.4; 1000 1.4; 2000 2.4; 4000 3.0; 8000 1.2; 16000 2.0"
        ),
        Entry(
            name = "1MORE SonoFlow (ANC)",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.8; 31 -1.4; 62 -1.8; 125 -1.4; 250 -0.6; 500 0.6; 1000 1.2; 2000 1.8; 4000 2.4; 8000 0.8; 16000 1.4"
        ),
        Entry(
            name = "EarFun Air Pro 3 / 4",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -1.4; 31 -2.0; 62 -2.4; 125 -2.0; 250 -1.0; 500 0.6; 1000 1.2; 2000 1.8; 4000 2.2; 8000 0.6; 16000 1.0"
        ),
        Entry(
            name = "TOZO T10 / NC9",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 31 -2.5; 62 -3.0; 125 -2.2; 250 -1.0; 500 0.5; 1000 1.2; 2000 2.0; 4000 2.4; 8000 0.8; 16000 1.2"
        ),
        Entry(
            name = "Moondrop Space Travel",
            source = "AutoEq / Crinacle",
            graphicEq = "GraphicEQ: 20 0.8; 31 0.5; 62 0.2; 125 -0.4; 250 -0.2; 500 0.2; 1000 0.4; 2000 0.6; 4000 0.4; 8000 -0.8; 16000 0.2"
        ),
        Entry(
            name = "Audio-Technica ATH-M50x / BT2",
            source = "AutoEq / Oratory1990",
            graphicEq = "GraphicEQ: 20 1.4; 31 0.6; 62 -0.8; 125 -1.6; 250 -0.8; 500 0.4; 1000 0.8; 2000 1.4; 4000 1.6; 8000 -1.2; 16000 1.0"
        ),
        Entry(
            name = "Audio-Technica ATH-TWX9",
            source = "AutoEq",
            graphicEq = "GraphicEQ: 20 -0.4; 31 -0.8; 62 -1.2; 125 -1.0; 250 -0.4; 500 0.4; 1000 1.0; 2000 1.6; 4000 2.0; 8000 0.6; 16000 1.0"
        )
    )

    private val INDEX_LINK_REGEX = Regex("""^\s*[-*]\s*\[([^\]]+)]\(\.?/([^)]+)\)""")

    /**
     * Loads and caches the full jaakkopasanen/AutoEq index from GitHub raw content.
     */
    suspend fun loadOnlineIndex(): Result<List<Entry>> = withContext(Dispatchers.IO) {
        cachedOnlineEntries?.let { return@withContext Result.success(it) }
        runCatching {
            val conn = (URL(AUTOEQ_INDEX_URL).openConnection() as HttpURLConnection).apply {
                connectTimeout = 8000
                readTimeout = 10000
                setRequestProperty("User-Agent", "realness-app")
            }
            val text = try {
                if (conn.responseCode !in 200..299) {
                    error("HTTP ${conn.responseCode}")
                }
                conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            } finally {
                conn.disconnect()
            }

            val parsed = ArrayList<Entry>(4000)
            for (line in text.lineSequence()) {
                val match = INDEX_LINK_REGEX.find(line) ?: continue
                val name = match.groupValues[1].trim()
                val relPath = match.groupValues[2].trim().removePrefix("/")
                if (name.isEmpty() || relPath.isEmpty()) continue
                val source = relPath.substringBefore('/', "AutoEq")
                parsed.add(
                    Entry(
                        name = name,
                        source = "GitHub AutoEq ($source)",
                        graphicEq = null,
                        repoRelPath = relPath
                    )
                )
            }
            if (parsed.isEmpty()) error("Empty AutoEq index")
            cachedOnlineEntries = parsed
            parsed
        }
    }

    /**
     * Fetches the GraphicEQ.txt content for an online AutoEq directory entry.
     */
    suspend fun fetchOnlineGraphicEq(entry: Entry): Result<String> = withContext(Dispatchers.IO) {
        entry.graphicEq?.let { return@withContext Result.success(it) }
        val rel = entry.repoRelPath ?: return@withContext Result.failure(IllegalStateException("Missing path"))
        val modelLeaf = rel.substringAfterLast('/')
        val encodedRel = rel.split('/').joinToString("/") { encodePathSegment(it) }
        val encodedFile = encodePathSegment("$modelLeaf GraphicEQ.txt")
        val encodedFallbackFile = encodePathSegment("GraphicEQ.txt")

        runCatching {
            fetchTextUrl("$AUTOEQ_RESULTS_BASE$encodedRel/$encodedFile")
                ?: fetchTextUrl("$AUTOEQ_RESULTS_BASE$encodedRel/$encodedFallbackFile")
                ?: error("GraphicEQ.txt not found")
        }
    }

    private fun fetchTextUrl(urlStr: String): String? {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            connectTimeout = 8000
            readTimeout = 8000
            setRequestProperty("User-Agent", "realness-app")
        }
        return try {
            if (conn.responseCode !in 200..299) null
            else conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }.takeIf { it.isNotBlank() }
        } finally {
            conn.disconnect()
        }
    }

    private fun encodePathSegment(segment: String): String =
        URLEncoder.encode(segment, "UTF-8").replace("+", "%20")
}

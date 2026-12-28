package com.wjr.videokiosksync.playertv.core

import android.util.Log
import org.json.JSONArray
import org.json.JSONObject
import org.xmlpull.v1.XmlPullParser
import org.xmlpull.v1.XmlPullParserFactory
import java.io.BufferedReader
import java.io.InputStreamReader
import java.io.StringReader
import java.net.HttpURLConnection
import java.net.URL

data class RssFeedItem(
    val name: String,
    val url: String,
    val enabled: Boolean = true
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("Name", name)
        put("Url", url)
        put("Enabled", enabled)
    }

    companion object {
        fun fromJson(obj: JSONObject): RssFeedItem? {
            val url = obj.optString("Url", obj.optString("url", "")).trim()
            if (url.isEmpty()) return null
            val name = obj.optString("Name", obj.optString("name", "NOTÍCIAS")).trim().ifBlank { "NOTÍCIAS" }
            val enabled = obj.optBoolean("Enabled", obj.optBoolean("enabled", true))
            return RssFeedItem(name = name, url = url, enabled = enabled)
        }

        fun listFromJsonArray(arr: JSONArray?): List<RssFeedItem> {
            if (arr == null) return emptyList()
            val out = mutableListOf<RssFeedItem>()
            for (i in 0 until arr.length()) {
                val obj = arr.optJSONObject(i) ?: continue
                fromJson(obj)?.let { out.add(it) }
            }
            return out
        }
    }
}

data class RssHeadline(
    val feedName: String,
    val title: String,
    val fetchedAtMs: Long = System.currentTimeMillis()
)

object RssFeedService {
    const val MAX_STALE_MS = 2L * 60L * 60L * 1000L // 2h offline-first cache
    private const val CONNECT_TIMEOUT_MS = 8_000
    private const val READ_TIMEOUT_MS = 10_000
    private val HTML_TAG_REGEX = Regex("<[^>]+>")
    private val MULTI_SPACE_REGEX = Regex("\\s+")

    fun fetchAll(feeds: List<RssFeedItem>, maxPerFeed: Int): List<RssHeadline> {
        if (feeds.isEmpty()) return emptyList()
        val limit = maxPerFeed.coerceIn(1, 20)
        val now = System.currentTimeMillis()
        val out = mutableListOf<RssHeadline>()

        for (feed in feeds) {
            if (!feed.enabled || feed.url.isBlank()) continue
            val feedName = feed.name.trim().ifBlank { "NOTÍCIAS" }.uppercase()
            try {
                val titles = fetchFeedTitles(feed.url.trim(), limit)
                for (t in titles) {
                    out.add(RssHeadline(feedName = feedName, title = t, fetchedAtMs = now))
                }
            } catch (_: Exception) {
                // Ignora erro individual para não interromper os demais feeds
            }
        }
        return out
    }

    private fun fetchFeedTitles(urlString: String, maxItems: Int): List<String> {
        var currentUrl = urlString
        var xml: String? = null
        var redirects = 0

        while (redirects < 5) {
            if (!currentUrl.startsWith("http://", ignoreCase = true) &&
                !currentUrl.startsWith("https://", ignoreCase = true)
            ) {
                return emptyList()
            }
            var conn: HttpURLConnection? = null
            try {
                conn = (URL(currentUrl).openConnection() as HttpURLConnection).apply {
                    requestMethod = "GET"
                    connectTimeout = CONNECT_TIMEOUT_MS
                    readTimeout = READ_TIMEOUT_MS
                    instanceFollowRedirects = false
                    setRequestProperty("User-Agent", "Mozilla/5.0 VKS-TV/0.15")
                    setRequestProperty("Accept", "application/rss+xml, application/atom+xml, application/xml, text/xml, */*")
                }
                val code = conn.responseCode
                if (code in listOf(301, 302, 303, 307, 308)) {
                    val loc = conn.getHeaderField("Location")?.trim().orEmpty()
                    if (loc.isEmpty()) return emptyList()
                    currentUrl = URL(URL(currentUrl), loc).toString()
                    redirects++
                    continue
                }
                if (code !in 200..299) {
                    Log.w("VksRss", "HTTP $code ao buscar feed: $currentUrl")
                    return emptyList()
                }
                val contentType = conn.contentType.orEmpty()
                val charsetName = Regex("charset=([A-Za-z0-9._-]+)", RegexOption.IGNORE_CASE)
                    .find(contentType)?.groupValues?.getOrNull(1)
                val charset = try {
                    if (!charsetName.isNullOrBlank()) java.nio.charset.Charset.forName(charsetName) else Charsets.UTF_8
                } catch (_: Exception) {
                    Charsets.UTF_8
                }
                xml = BufferedReader(InputStreamReader(conn.inputStream, charset)).use { it.readText() }
                break
            } catch (e: Exception) {
                Log.w("VksRss", "Falha ao baixar feed $currentUrl: ${e.message}")
                return emptyList()
            } finally {
                try { conn?.disconnect() } catch (_: Exception) {}
            }
        }
        val body = xml ?: return emptyList()
        val parsed = parseXmlTitles(body, maxItems)
        Log.i("VksRss", "Feed $currentUrl retornou ${parsed.size} manchete(s)")
        return parsed
    }

    fun parseXmlTitles(xml: String, maxItems: Int): List<String> {
        if (xml.isBlank()) return emptyList()
        val titles = mutableListOf<String>()
        val seen = HashSet<String>()
        try {
            val factory = XmlPullParserFactory.newInstance().apply { isNamespaceAware = true }
            val parser = factory.newPullParser()
            parser.setInput(StringReader(xml.trimStart('\uFEFF', ' ', '\t', '\r', '\n')))

            var inEntry = false
            var inTitle = false
            val titleBuf = StringBuilder()
            var event = parser.eventType
            while (event != XmlPullParser.END_DOCUMENT && titles.size < maxItems) {
                when (event) {
                    XmlPullParser.START_TAG -> {
                        val tag = parser.name?.lowercase().orEmpty()
                        if (tag == "item" || tag == "entry") {
                            inEntry = true
                        } else if (inEntry && tag == "title") {
                            inTitle = true
                            titleBuf.setLength(0)
                        }
                    }
                    XmlPullParser.TEXT, XmlPullParser.CDSECT -> {
                        if (inEntry && inTitle) {
                            titleBuf.append(parser.text.orEmpty())
                        }
                    }
                    XmlPullParser.END_TAG -> {
                        val tag = parser.name?.lowercase().orEmpty()
                        if (inEntry && inTitle && tag == "title") {
                            val clean = cleanText(titleBuf.toString())
                            if (clean.length >= 4 && seen.add(clean.lowercase())) {
                                titles.add(clean)
                            }
                            inTitle = false
                            titleBuf.setLength(0)
                        }
                        if (tag == "item" || tag == "entry") {
                            inEntry = false
                            inTitle = false
                            titleBuf.setLength(0)
                        }
                    }
                }
                event = parser.next()
            }
        } catch (e: Exception) {
            Log.w("VksRss", "Erro ao analisar XML RSS: ${e.message}")
        }
        return titles
    }

    private fun cleanText(raw: String): String {
        val withEntities = Regex("&#(x?[0-9a-fA-F]+);").replace(raw) { m ->
            val v = m.groupValues[1]
            val code = if (v.startsWith("x", ignoreCase = true)) {
                v.substring(1).toIntOrNull(16)
            } else {
                v.toIntOrNull(10)
            }
            if (code != null && code in 32..0x10FFFF) String(Character.toChars(code)) else m.value
        }
        val decoded = withEntities
            .replace("&amp;", "&")
            .replace("&lt;", "<")
            .replace("&gt;", ">")
            .replace("&quot;", "\"")
            .replace("&#39;", "'")
            .replace("&apos;", "'")
            .replace("&nbsp;", " ")
        val text = decoded
            .replace(HTML_TAG_REGEX, " ")
            .replace(MULTI_SPACE_REGEX, " ")
            .trim()
        return if (text.length > 220) text.substring(0, 217).trimEnd() + "..." else text
    }
}

package com.wjr.videokiosksync.playertv.core

import org.json.JSONObject
import java.io.BufferedReader
import java.io.InputStreamReader
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

enum class WeatherIconKind {
    SUN,
    MOON,
    CLOUD,
    FOG,
    RAIN,
    STORM
}

data class WeatherForecastDay(
    val dayLabel: String,
    val weatherCode: Int,
    val maxTempC: Int,
    val minTempC: Int
) {
    val iconKind: WeatherIconKind
        get() = WeatherService.weatherKind(weatherCode, true)
}

data class WeatherData(
    val temperatureC: Int,
    val weatherCode: Int,
    val isDay: Boolean,
    val cityName: String,
    val updatedAtMs: Long = System.currentTimeMillis(),
    val forecastDays: List<WeatherForecastDay> = emptyList()
) {
    val iconKind: WeatherIconKind
        get() = WeatherService.weatherKind(weatherCode, isDay)

    val conditionLabel: String
        get() = WeatherService.conditionLabel(weatherCode)
}

object WeatherService {
    const val MAX_STALE_MS = 2L * 60L * 60L * 1000L // 2h offline-first cache
    private const val CONNECT_TIMEOUT_MS = 8_000
    private const val READ_TIMEOUT_MS = 10_000

    fun conditionLabel(code: Int): String = when (code) {
        0 -> "Céu limpo"
        1, 2 -> "Parc. nublado"
        3 -> "Nublado"
        45, 48 -> "Neblina"
        in 51..67, in 80..82 -> "Chuva"
        in 71..77, 85, 86 -> "Granizo/Neve"
        in 95..99 -> "Tempestade"
        else -> "Estável"
    }

    private fun dayShortPtBr(isoDate: String): String {
        return try {
            val parts = isoDate.split("-")
            if (parts.size != 3) return ""
            val cal = java.util.Calendar.getInstance()
            cal.clear()
            cal.set(parts[0].toInt(), parts[1].toInt() - 1, parts[2].toInt())
            when (cal.get(java.util.Calendar.DAY_OF_WEEK)) {
                java.util.Calendar.SUNDAY -> "DOM"
                java.util.Calendar.MONDAY -> "SEG"
                java.util.Calendar.TUESDAY -> "TER"
                java.util.Calendar.WEDNESDAY -> "QUA"
                java.util.Calendar.THURSDAY -> "QUI"
                java.util.Calendar.FRIDAY -> "SEX"
                java.util.Calendar.SATURDAY -> "SÁB"
                else -> ""
            }
        } catch (_: Exception) {
            ""
        }
    }

    fun weatherKind(code: Int, isDay: Boolean): WeatherIconKind = when (code) {
        0 -> if (isDay) WeatherIconKind.SUN else WeatherIconKind.MOON
        1, 2, 3 -> WeatherIconKind.CLOUD
        45, 48 -> WeatherIconKind.FOG
        in 51..67, in 80..82, in 71..77, 85, 86 -> WeatherIconKind.RAIN
        in 95..99 -> WeatherIconKind.STORM
        else -> if (isDay) WeatherIconKind.SUN else WeatherIconKind.MOON
    }

    fun resolveCity(cityName: String): Triple<Double, Double, String>? {
        val clean = cityName.trim()
        if (clean.isEmpty()) return null
        return try {
            val encoded = URLEncoder.encode(clean, "UTF-8")
            val json = httpGet("https://geocoding-api.open-meteo.com/v1/search?name=$encoded&count=1&language=pt")
                ?: return null
            val arr = JSONObject(json).optJSONArray("results") ?: return null
            if (arr.length() == 0) return null
            val first = arr.optJSONObject(0) ?: return null
            val lat = first.optDouble("latitude", Double.NaN)
            val lon = first.optDouble("longitude", Double.NaN)
            val resolvedName = first.optString("name", clean).trim().ifBlank { clean }
            if (lat.isNaN() || lon.isNaN()) null else Triple(lat, lon, resolvedName)
        } catch (_: Exception) {
            null
        }
    }

    fun resolveByIp(): Triple<Double, Double, String>? {
        return try {
            val json = httpGet("https://ipwho.is/") ?: return null
            val obj = JSONObject(json)
            if (!obj.optBoolean("success", true)) return null
            val lat = obj.optDouble("latitude", Double.NaN)
            val lon = obj.optDouble("longitude", Double.NaN)
            val city = obj.optString("city", "").trim()
            if (lat.isNaN() || lon.isNaN()) null else Triple(lat, lon, city)
        } catch (_: Exception) {
            null
        }
    }

    fun fetchCurrentWeather(lat: Double, lon: Double, cityLabel: String): WeatherData? {
        return try {
            val url = "https://api.open-meteo.com/v1/forecast?latitude=$lat&longitude=$lon&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=4&timezone=auto"
            val json = httpGet(url) ?: return null
            val root = JSONObject(json)
            val current = root.optJSONObject("current") ?: return null
            val temp = current.optDouble("temperature_2m", Double.NaN)
            if (temp.isNaN()) return null
            val code = current.optInt("weather_code", 0)
            val isDay = current.optInt("is_day", 1) == 1
            val forecast = mutableListOf<WeatherForecastDay>()
            try {
                val daily = root.optJSONObject("daily")
                val times = daily?.optJSONArray("time")
                val codes = daily?.optJSONArray("weather_code")
                val maxs = daily?.optJSONArray("temperature_2m_max")
                val mins = daily?.optJSONArray("temperature_2m_min")
                if (times != null && codes != null && maxs != null && mins != null) {
                    val n = minOf(times.length(), codes.length(), maxs.length(), mins.length())
                    val startIdx = if (n >= 2) 1 else 0
                    for (i in startIdx until n) {
                        if (forecast.size >= 3) break
                        val label = dayShortPtBr(times.optString(i, "")).ifBlank { "D+$i" }
                        val fCode = codes.optInt(i, 0)
                        val fMax = Math.round(maxs.optDouble(i, temp)).toInt()
                        val fMin = Math.round(mins.optDouble(i, temp)).toInt()
                        forecast.add(WeatherForecastDay(label, fCode, fMax, fMin))
                    }
                }
            } catch (_: Exception) {}
            WeatherData(
                temperatureC = Math.round(temp).toInt(),
                weatherCode = code,
                isDay = isDay,
                cityName = cityLabel.trim(),
                updatedAtMs = System.currentTimeMillis(),
                forecastDays = forecast
            )
        } catch (_: Exception) {
            null
        }
    }

    private fun httpGet(urlString: String): String? {
        var conn: HttpURLConnection? = null
        return try {
            conn = (URL(urlString).openConnection() as HttpURLConnection).apply {
                requestMethod = "GET"
                connectTimeout = CONNECT_TIMEOUT_MS
                readTimeout = READ_TIMEOUT_MS
                instanceFollowRedirects = true
                setRequestProperty("User-Agent", "VKS-TV/0.10")
            }
            if (conn.responseCode !in 200..299) return null
            BufferedReader(InputStreamReader(conn.inputStream, Charsets.UTF_8)).use { it.readText() }
        } catch (_: Exception) {
            null
        } finally {
            try { conn?.disconnect() } catch (_: Exception) {}
        }
    }
}

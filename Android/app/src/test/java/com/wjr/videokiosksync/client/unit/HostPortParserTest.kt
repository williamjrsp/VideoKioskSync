package com.wjr.videokiosksync.client.unit

import com.wjr.videokiosksync.client.AppInfo
import com.wjr.videokiosksync.client.network.HostPort
import com.wjr.videokiosksync.client.network.HostPortParser
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class HostPortParserTest {

    @Test
    fun parse_plainIpv4AndHostname_useDefaultPort() {
        assertEquals(HostPort("192.168.1.10", AppInfo.DEFAULT_HTTP_PORT), HostPortParser.parse("192.168.1.10"))
        assertEquals(HostPort("totem-lobby.local", AppInfo.DEFAULT_HTTP_PORT), HostPortParser.parse("totem-lobby.local"))
        assertEquals(HostPort("10.0.0.5", 9100), HostPortParser.parse("10.0.0.5", defaultPort = 9100))
    }

    @Test
    fun parse_explicitPortBoundaries_accepts1To65535() {
        assertEquals(HostPort("192.168.1.10", 1), HostPortParser.parse("192.168.1.10:1"))
        assertEquals(HostPort("192.168.1.10", 80), HostPortParser.parse("192.168.1.10:80"))
        assertEquals(HostPort("192.168.1.10", 48899), HostPortParser.parse("192.168.1.10:48899"))
        assertEquals(HostPort("192.168.1.10", 65535), HostPortParser.parse("192.168.1.10:65535"))
    }

    @Test
    fun parse_invalidPorts_returnsNull() {
        assertNull(HostPortParser.parse("192.168.1.10:0"))
        assertNull(HostPortParser.parse("192.168.1.10:-1"))
        assertNull(HostPortParser.parse("192.168.1.10:65536"))
        assertNull(HostPortParser.parse("192.168.1.10:70000"))
        assertNull(HostPortParser.parse("192.168.1.10:abc"))
        assertNull(HostPortParser.parse("192.168.1.10:+80"))
        assertNull(HostPortParser.parse("192.168.1.10:"))
        assertNull(HostPortParser.parse(":48899"))
    }

    @Test
    fun parse_schemesPathsQueriesAndWhitespace_strippedCleanly() {
        assertEquals(HostPort("10.0.0.5", 80), HostPortParser.parse("  http://10.0.0.5:80/api/info  "))
        assertEquals(HostPort("10.0.0.5", 9000), HostPortParser.parse("HTTPS://10.0.0.5:9000/api/status?x=1"))
        assertEquals(HostPort("totem.local", 48899), HostPortParser.parse("Http://totem.local/media#top"))
        assertEquals(HostPort("192.168.0.20", 48899), HostPortParser.parse("https://192.168.0.20"))
    }

    @Test
    fun parse_bracketedIpv6_handlesWithAndWithoutPortAndRejectsInvalid() {
        assertEquals(HostPort("::1", 48899), HostPortParser.parse("[::1]:48899"))
        assertEquals(HostPort("2001:db8::1", AppInfo.DEFAULT_HTTP_PORT), HostPortParser.parse("[2001:db8::1]"))
        assertEquals(HostPort("2001:db8::1", 9002), HostPortParser.parse("[2001:db8::1]", defaultPort = 9002))
        assertEquals(HostPort("::1", 9123), HostPortParser.parse("http://[::1]:9123/api/status"))

        assertNull(HostPortParser.parse("[::1]:0"))
        assertNull(HostPortParser.parse("[::1]:65536"))
        assertNull(HostPortParser.parse("[::1]:-80"))
        assertNull(HostPortParser.parse("[::1]:port"))
        assertNull(HostPortParser.parse("[::1]:"))
        assertNull(HostPortParser.parse("[]"))
        assertNull(HostPortParser.parse("[   ]"))
        assertNull(HostPortParser.parse("[::1"))
        assertNull(HostPortParser.parse("[::1]extra"))
    }

    @Test
    fun parse_unbracketedIpv6_usesDefaultPort() {
        assertEquals(HostPort("::1", AppInfo.DEFAULT_HTTP_PORT), HostPortParser.parse("::1"))
        assertEquals(HostPort("::ffff:192.0.2.1", AppInfo.DEFAULT_HTTP_PORT), HostPortParser.parse("::ffff:192.0.2.1"))
        assertEquals(HostPort("::1", AppInfo.DEFAULT_HTTP_PORT), HostPortParser.parse("http://::1/api/status"))
        assertEquals(HostPort("2001:db8::1", 9090), HostPortParser.parse("2001:db8::1", defaultPort = 9090))
    }

    @Test
    fun parse_blankSchemeOnlyOrInternalWhitespace_returnsNull() {
        assertNull(HostPortParser.parse(""))
        assertNull(HostPortParser.parse("   \t\n  "))
        assertNull(HostPortParser.parse("http://"))
        assertNull(HostPortParser.parse("https:///api/info"))
        assertNull(HostPortParser.parse(":"))
        assertNull(HostPortParser.parse(":0"))
        assertNull(HostPortParser.parse("192.168.1.10 :48899"))
        assertNull(HostPortParser.parse("192.168.1.10: 8899"))
        assertNull(HostPortParser.parse("192.168.1.10\t:48899"))
        assertNull(HostPortParser.parse("my host:48899"))
        assertNull(HostPortParser.parse("[::1] :48899"))
        assertNull(HostPortParser.parse("[::1]: 8899"))
        assertNull(HostPortParser.parse("[ ::1 ]"))
        assertNull(HostPortParser.parse("[:: 1]:48899"))
        assertNull(HostPortParser.parse("http:// 192.168.1.10"))
        assertNull(HostPortParser.parse("https:// 192.168.1.10:48899"))
        assertNull(HostPortParser.parse("http://\t[::1]:48899"))
        assertNull(HostPortParser.parse("192.168.1.10 /api/info"))
        assertNull(HostPortParser.parse("[::1]]"))
        assertNull(HostPortParser.parse("192.168.1.10]"))
        assertNull(HostPortParser.parse("[a[b]:48899"))
        assertEquals(HostPort("10.0.0.5", 80), HostPortParser.parse("  http://10.0.0.5:80/my video  "))
    }
}

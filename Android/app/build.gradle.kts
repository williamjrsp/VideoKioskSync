plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "com.wjr.videokiosksync.client"
    compileSdk = 35

    defaultConfig {
        applicationId = "com.wjr.videokiosksync.client"
        minSdk = 26
        targetSdk = 35
        versionCode = 1
        versionName = "1.0"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
    buildFeatures {
        compose = true
    }

    testOptions {
        unitTests {
            isIncludeAndroidResources = true
            isReturnDefaultValues = true
        }
    }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2024.10.01"))
    implementation("androidx.core:core-ktx:1.15.0")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.8.7")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.8.7")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-graphics")
    implementation("androidx.compose.ui:ui-tooling-preview")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    implementation("androidx.media3:media3-exoplayer:1.4.1")
    implementation("androidx.media3:media3-ui:1.4.1")
    implementation("io.coil-kt:coil-compose:2.7.0")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.9.0")

    testImplementation(platform("androidx.compose:compose-bom:2024.10.01"))
    debugImplementation(platform("androidx.compose:compose-bom:2024.10.01"))
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.jetbrains.kotlinx:kotlinx-coroutines-test:1.9.0")
    testImplementation("org.robolectric:robolectric:4.13")
    testImplementation("androidx.compose.ui:ui-test-junit4")
    debugImplementation("androidx.compose.ui:ui-test-manifest")
    testImplementation("androidx.test:core-ktx:1.6.1")
    testImplementation("org.json:json:20240303")

    val jmodFile = file("${System.getProperty("java.home")}/jmods/jdk.httpserver.jmod")
    if (jmodFile.exists()) {
        val extractJdkHttpServer = tasks.register<org.gradle.jvm.tasks.Jar>("extractJdkHttpServer") {
            archiveFileName.set("jdk-httpserver.jar")
            destinationDirectory.set(layout.buildDirectory.dir("intermediates/jdk_httpserver"))
            from(zipTree(jmodFile)) {
                include("classes/**")
                exclude("classes/module-info.class")
                eachFile {
                    path = path.removePrefix("classes/")
                }
                includeEmptyDirs = false
            }
        }
        testCompileOnly(files(extractJdkHttpServer.map { it.archiveFile }))
    }
}

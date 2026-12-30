plugins {
    alias(libs.plugins.android)
    alias(libs.plugins.kotlin.android)
}

android {
    namespace = "com.lnstudios.telatradutor"
    compileSdk = 36
    ndkVersion = "27.3.13750724"

    defaultConfig {
        applicationId = "com.lnstudios.telatradutor"
        minSdk = 26
        targetSdk = 36
        versionCode = 1
        versionName = "1.0.0"
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        externalNativeBuild { cmake { arguments += "-DANDROID_STL=c++_static" } }
    }

    externalNativeBuild { cmake { path = file("../motor/CMakeLists.txt") } }

    // As letras (Inter) sao as mesmas do programa de computador.
    sourceSets["main"].assets.srcDir("../../src/TelaTradutor.App/Fonts")

    signingConfigs {
        // A chave de publicar nunca vem para o repositorio: chega pelo ambiente. Sem ela, a versao de experimentar sai com a chave de testes.
        System.getenv("CHAVE_ANDROID")?.takeIf { it.isNotEmpty() }?.let { chave ->
            create("publicar") {
                storeFile = file(chave)
                storePassword = System.getenv("CHAVE_ANDROID_SENHA")
                keyAlias = System.getenv("CHAVE_ANDROID_NOME")
                keyPassword = System.getenv("CHAVE_ANDROID_SENHA")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "encolher.pro")
            signingConfig = signingConfigs.findByName("publicar") ?: signingConfigs["debug"]
        }
    }

    // Um arquivo para cada processador (o de quase todo celular e o arm64-v8a) e um que serve em qualquer um.
    splits {
        abi {
            isEnable = true
            reset()
            include("arm64-v8a", "armeabi-v7a", "x86_64")
            isUniversalApk = true
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    packaging { resources.excludes += listOf("kotlin/**", "DebugProbesKt.bin", "META-INF/*.version", "META-INF/*.kotlin_module") }

    lint {
        textReport = true
        // Versoes novas das bibliotecas nao sao erro; o aplicativo nao usa androidx nem XML de telas, e por enquanto so fala portugues.
        disable += listOf("GradleDependency", "AndroidGradlePluginVersion", "NewerVersionAvailable", "OldTargetApi", "UseKtx", "ExifInterface", "ViewConstructor", "SetTextI18n")
    }

    testOptions {
        unitTests {
            isIncludeAndroidResources = true
            all { task ->
                task.maxHeapSize = "2g"
                // O motor em C++ compilado para este computador, e a pasta dos idiomas ja baixados.
                task.dependsOn(":nucleo:motorCompila")
                task.systemProperty("java.library.path", rootDir.resolve("nucleo/build/motor").path)
                task.systemProperty("idiomas", System.getenv("IDIOMAS") ?: "")
                task.systemProperty("paginas", file("src/androidTest/assets/paginas").path)
                task.systemProperty("telas", layout.buildDirectory.dir("telas").get().asFile.path)
                task.systemProperty("robolectric.graphicsMode", "NATIVE")
                task.testLogging {
                    showStandardStreams = true
                    exceptionFormat = org.gradle.api.tasks.testing.logging.TestExceptionFormat.FULL
                }
            }
        }
    }
}

kotlin { compilerOptions { jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17 } }

dependencies {
    implementation(project(":nucleo"))
    implementation(libs.bundles.leitor)
    testImplementation(libs.junit)
    testImplementation(libs.robolectric)
    androidTestImplementation(libs.prova)
    androidTestImplementation(libs.prova.junit)
}

// O nucleo nao usa nada do Android: compila e se prova em qualquer computador, com o mesmo motor em C++ que vai no aplicativo.
plugins { alias(libs.plugins.kotlin.jvm) }

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
        allWarningsAsErrors = true
    }
}

java {
    sourceCompatibility = JavaVersion.VERSION_17
    targetCompatibility = JavaVersion.VERSION_17
}

// O que as duas versoes do programa leem do mesmo arquivo.
sourceSets.main { resources.srcDir("../../dados") }

dependencies { testImplementation(libs.junit) }

val motor = layout.projectDirectory.dir("../motor")
val aqui = layout.buildDirectory.dir("motor")

val motorConfigura by tasks.registering(Exec::class) {
    inputs.file(motor.file("CMakeLists.txt"))
    outputs.file(aqui.map { it.file("CMakeCache.txt") })
    commandLine("cmake", "-S", motor.asFile.path, "-B", aqui.get().asFile.path, "-DCMAKE_BUILD_TYPE=Release")
    environment("JAVA_HOME", System.getProperty("java.home"))
}

val motorCompila by tasks.registering(Exec::class) {
    dependsOn(motorConfigura)
    inputs.dir(motor)
    outputs.file(aqui.map { it.file("libmotor.so") })
    commandLine("cmake", "--build", aqui.get().asFile.path, "--target", "motor", "-j", "4")
}

tasks.test {
    dependsOn(motorCompila)
    systemProperty("java.library.path", aqui.get().asFile.path)
    // A pasta dos idiomas ja baixados, para a prova que traduz de verdade.
    systemProperty("idiomas", providers.gradleProperty("idiomas").getOrElse(System.getenv("IDIOMAS") ?: ""))
    testLogging {
        events("failed", "skipped")
        showStandardStreams = true
        exceptionFormat = org.gradle.api.tasks.testing.logging.TestExceptionFormat.SHORT
    }
}

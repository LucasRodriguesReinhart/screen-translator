# O motor em C++ acha os metodos pelo nome da classe e do metodo.
-keepclasseswithmembers,includedescriptorclasses class com.lnstudios.telatradutor.nucleo.** { native <methods>; }

# Mensagens de erro que ainda dizem onde foi.
-keepattributes SourceFile,LineNumberTable
-renamesourcefileattribute SourceFile

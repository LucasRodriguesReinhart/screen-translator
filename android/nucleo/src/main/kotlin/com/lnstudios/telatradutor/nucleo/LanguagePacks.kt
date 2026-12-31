package com.lnstudios.telatradutor.nucleo

/** Para que serve cada arquivo do pacote. */
enum class PackRole { Model, Vocabulary, TargetVocabulary, Shortlist }

/** Um arquivo do pacote. Vem comprimido ([packed] bytes) e so vale com o tamanho e a soma SHA-256 que tem depois de aberto. */
data class PackFile(val role: PackRole, val name: String, val packed: Long, val bytes: Long, val sha256: String) {
    /** O nome no disco: o publicado, sem o ".gz". */
    val fileName get() = name.removeSuffix(".gz")
}

/**
 * Um par de linguas que se traduz no aparelho. Um dos lados e sempre o ingles: os outros pares passam por ele. Um pacote [own] e
 * nosso e vem dentro do aplicativo, em [path]: nunca e baixado nem apagado.
 */
class LanguagePack internal constructor(val source: String, val target: String, val path: String, val files: List<PackFile>, val own: Boolean = false) {
    val id get() = "$source-$target"

    /** A lingua do par que nao e o ingles: e por ela que a pessoa conhece o pacote. */
    val foreign get() = if (source == "en") target else source
    val downloadBytes get() = files.sumOf { it.packed }
    val bytes get() = files.sumOf { it.bytes }
    fun url(file: PackFile) = "$SITE$path/${file.name}"
    override fun toString() = id

    companion object {
        private const val SITE = "https://storage.googleapis.com/moz-fx-translations-data--303e-prod-translations-data/models/"

        /** "pt-BR" e "pt" usam o mesmo pacote; o chines tem um para cada escrita. */
        fun code(language: String) = when (language) {
            "zh-CN", "zh-TW" -> language
            "zh" -> "zh-CN"
            else -> language.substringBefore('-').lowercase()
        }

        /** Os pacotes para ir de uma lingua a outra, na ordem; vazio se ja e a mesma, null se nao ha caminho. */
        fun route(source: String, target: String): List<LanguagePack>? {
            val from = code(source)
            val to = code(target)
            if (from == to) return emptyList()
            find(from, to)?.let { return listOf(it) }
            return listOf(find(from, "en") ?: return null, find("en", to) ?: return null)
        }

        private fun find(from: String, to: String) = all.firstOrNull { it.source == from && it.target == to }

        private fun pack(source: String, target: String, path: String, vararg files: PackFile) = LanguagePack(source, target, path, files.asList())
        private fun own(source: String, target: String, vararg files: PackFile) = LanguagePack(source, target, "idiomas/$source-$target", files.asList(), own = true)
        private fun model(name: String, packed: Long, bytes: Long, sum: String) = PackFile(PackRole.Model, name, packed, bytes, sum)
        private fun vocab(name: String, packed: Long, bytes: Long, sum: String) = PackFile(PackRole.Vocabulary, name, packed, bytes, sum)
        private fun other(name: String, packed: Long, bytes: Long, sum: String) = PackFile(PackRole.TargetVocabulary, name, packed, bytes, sum)
        private fun list(name: String, packed: Long, bytes: Long, sum: String) = PackFile(PackRole.Shortlist, name, packed, bytes, sum)

        /** Os mesmos modelos do programa de PC: os que a Mozilla publica para o Firefox (licenca MPL 2.0), e o nosso. Ver LanguagePacks.cs. */
        val all: List<LanguagePack> = listOf(
            pack("pt", "en", "pt-en/retrain_hr_drxrs5bGSsOWvfK9lyZISw/exported",
                model("model.pten.intgemm.alphas.bin.gz", 22_700_409, 31_561_787, "7b854f1ec5a485dd33efd7c1bc01dd7d5a57f566957c5e47722af333f0ce9157"),
                vocab("vocab.pten.spm.gz", 408_686, 816_726, "d9f46182823d5bbc84201252b2dfcac28f63e561f0ec827ed858f241864c9def"),
                list("lex.50.50.pten.s2t.bin.gz", 2_487_847, 4_634_492, "2685d8b6530be92a4db4cc61f15a097eb114552be15cb6c1699e9d2d99d24470")),
            // O nosso: parte do modelo da Mozilla e segue treinando em falas de quadrinhos, manchetes e portugues do Brasil (tools/tradutor).
            own("en", "pt",
                model("model.enpt.1.bin", 31_561_787, 31_561_787, "14d7843eed43cbb50507470b51b324e15a6fbbbdb809a8be6398b4dbcbbef6e8"),
                vocab("vocab.enpt.spm", 816_726, 816_726, "d9f46182823d5bbc84201252b2dfcac28f63e561f0ec827ed858f241864c9def"),
                list("lex.enpt.1.bin", 4_145_560, 4_145_560, "79c28bd9fce9234f73efa2328229b3509ca75cebfff687e3a78775c77fd045fb")),
            pack("es", "en", "es-en/retrain_hr_HbNjJ60BTwmVTbhfFxuduA/exported",
                model("model.esen.intgemm.alphas.bin.gz", 23_288_494, 31_561_787, "4aed7734152ae0045d1a69ae49c86cfda18f53c61f90e95e1d1de1c7c7c3b033"),
                vocab("vocab.esen.spm.gz", 409_312, 816_054, "5ae254fa9b15aa182e70fd2a6186b1333c63a29a48043a9224c6aa4fcac058ad"),
                list("lex.50.50.esen.s2t.bin.gz", 2_543_246, 4_636_248, "e2610211d3b9577d012638fe7e7e74ed7b4b708ce96b9e792e67c282a6492daa")),
            pack("en", "es", "en-es/retrain_hr_fix_names_CUAEXUHoQum_cFqh-ZAryw/exported",
                model("model.enes.intgemm.alphas.bin.gz", 22_698_792, 31_561_787, "3b1c399511c01c84c36fae5c0524df44096288efdc8236e182b5c97d7ad2244c"),
                vocab("vocab.enes.spm.gz", 409_312, 816_054, "5ae254fa9b15aa182e70fd2a6186b1333c63a29a48043a9224c6aa4fcac058ad"),
                list("lex.50.50.enes.s2t.bin.gz", 2_265_250, 4_198_436, "7d51237c0a07027dcd61643cfbbb0f8c48597d19907ef53d2cae9d6bec2cf25c")),
            pack("ja", "en", "ja-en/cjk_retrain_base-memory_NLRJLD_pQFyrvgKtbie2nA/exported",
                model("model.jaen.intgemm.alphas.bin.gz", 32_577_435, 43_977_787, "3a603e20bfe1be86071913f9e23ab5129075bc0a8490151020ac4821e4f17302"),
                vocab("vocab.jaen.spm.gz", 746_616, 1_443_222, "5cb217758bae05877bb3f0c2f612e4e7c1e4cb03c10db11f4a47098d7ae62919"),
                list("lex.50.50.jaen.s2t.bin.gz", 4_819_610, 9_348_172, "525f412f0d210536c2933c78ae395fa0bf2b5ee6cc5dda61ebc2e79410ebaee4")),
            pack("en", "ja", "en-ja/llmaat_finetune10M_qe8_f2_ApiGGQIwTKuF9i_k3n9Q2Q/exported",
                model("model.enja.intgemm.alphas.bin.gz", 33_052_218, 43_849_787, "59ae659f9bb63e4f81f474fe3c03d3f4499434b5f9e779fab7c12a45f31fd562"),
                vocab("srcvocab.enja.spm.gz", 404_352, 796_275, "970c98d174fc01e0339fbabbf45af36a4be3f26f819ec1a5ea1189f71e091889"),
                other("trgvocab.enja.spm.gz", 431_278, 827_144, "3b3d9f8f3a034d98d0a476f1794fa79c01e4e98a967ceb6777a66ba2d03ec1e1"),
                list("lex.50.50.enja.s2t.bin.gz", 2_341_409, 4_128_360, "edfb7eb47b98a2689b804ab3614c31b24f1257aa54b1154da3d85e1ae8152d9f")),
            pack("zh-CN", "en", "zh-en/cjk_retrain_base-memory_cNY_yaJCStGwnTeXgW8A5w/exported",
                model("model.zhen.intgemm.alphas.bin.gz", 32_726_806, 43_977_787, "5cd149601802fc8a18124a1c1306144dbbedc058630c4ddb2d53aa76fa9c7c06"),
                vocab("vocab.zhen.spm.gz", 738_862, 1_359_697, "dff594318ab7d8b7b60b844ab98ebe6b932ae8045fab15235404c787715965b3"),
                list("lex.50.50.zhen.s2t.bin.gz", 4_822_158, 9_219_192, "8524dd4c93ffd7f0ae7be32f77a7c14fea7cdbbebe34ea6ad0ec368d5ddd8b13")),
            pack("en", "zh-CN", "en-zh/llmaat_finetune10M_qe8_f2_ByQcSxGXQRqGi-UTxYE43g/exported",
                model("model.enzh.intgemm.alphas.bin.gz", 33_375_922, 43_849_787, "4e5accc141373565ddc8fa1565bceaa8d0c3482a82cab8131c719ebcc6c2157c"),
                vocab("srcvocab.enzh.spm.gz", 407_784, 806_952, "bd9b65504acc6d9726dd281f7defc2adb7c2c22d0688fe2f84697de25197c8c5"),
                other("trgvocab.enzh.spm.gz", 425_748, 772_004, "aded6993c36e440284d11cec3f6b8aef9c0e43188a772d80be342a713adf223d"),
                list("lex.50.50.enzh.s2t.bin.gz", 2_536_039, 4_485_184, "8575d8daa10e2dbff316dcdf8e1ce475357bcc2c92bdc63b736a2d5add22f681")),
            pack("zh-TW", "en", "zh_hant-en/zh_hant_openlid_zh_tw_lr0002_WJi5Ozi7SZWC6hgfD5GhTA/exported",
                model("model.zh_hanten.intgemm.alphas.bin.gz", 33_653_648, 43_849_787, "0aee91790894458f5d367551f6edcd4c9cb97852c34f221bcbf9f4701ebcf0cd"),
                vocab("srcvocab.zh_hanten.spm.gz", 423_691, 769_669, "5cc6a76611dbf86219f109141533606b15ecb34eee83673bb86b2c16b14734db"),
                other("trgvocab.zh_hanten.spm.gz", 408_143, 812_572, "7bf002db37c10d3b114cc5588d7fdcb16c57d0fd1e2c34354c22cc9f0b6c3c29"),
                list("lex.50.50.zh_hanten.s2t.bin.gz", 3_268_812, 6_385_944, "aa7daf6cfc85c0cd2c10e2944d66f6da55497c9c6408789f3adfded4074c2fb1")),
            pack("en", "zh-TW", "en-zh_hant/zh_hant_llmaat_finetune10M_qe8_f2_aQ8azdOMQOSBVjBDOVDIZQ/exported",
                model("model.enzh_hant.intgemm.alphas.bin.gz", 33_291_007, 43_849_787, "559ab90d723a58c1f1e2ab7cc12137bc667af5ba3e325e3eb30b5cdc930db520"),
                vocab("srcvocab.enzh_hant.spm.gz", 404_976, 803_694, "2266df70492162a249ab1c0154f929bd6098b246544c666c1a0d5a24dde7d2ea"),
                other("trgvocab.enzh_hant.spm.gz", 416_659, 751_671, "22b91a4436d70b91ab8777c677252ab5fae2bc284d71f977df5206c110e3444c"),
                list("lex.50.50.enzh_hant.s2t.bin.gz", 2_290_215, 4_057_188, "d891404d1436a7334df12539fe30a26f9e9f2b80bd42fdb8b5f8849e8a1e942b")),
            pack("ko", "en", "ko-en/cjk_retrain_base-memory_QgYNtG3BTzKBFSV1wl06Pg/exported",
                model("model.koen.intgemm.alphas.bin.gz", 32_152_814, 43_977_787, "7cb30cbc0a86e242084756445268a2346136771c92b884d9b4ebb077f67d5507"),
                vocab("vocab.koen.spm.gz", 706_864, 1_410_063, "1c72b740ab793cdc3a8f16913dd6b4e806c77421077dd2d85edeb7be38418598"),
                list("lex.50.50.koen.s2t.bin.gz", 4_381_854, 8_617_516, "b26291f063ce216a74239275f0485534a38111203e59d42a2a56ba62d6eeb196")),
            pack("en", "ko", "en-ko/cjk_retrain_base-memory_GP50C3MpQ9apCWZOW-f3PA/exported",
                model("model.enko.intgemm.alphas.bin.gz", 33_738_001, 43_849_787, "ffe5ef2ce3f2e944055e35310bab186f6a70d533a0ee4394adf716a0e383afbb"),
                vocab("srcvocab.enko.spm.gz", 402_480, 791_280, "8d4e3141868efd410eb86c2b60d41aa6bc6b46e4c4b2c0b85e3792493c69d802"),
                other("trgvocab.enko.spm.gz", 412_614, 815_353, "2ece21b28dd7022d36127d17423a74dabf544787dfc1cf614f7b565f93a4a1d3"),
                list("lex.50.50.enko.s2t.bin.gz", 3_471_311, 6_449_612, "96efba97d4bb93ab362e5569bea0f115184d2f68d63b67305ee663c18e32fbeb")),
            pack("fr", "en", "fr-en/retrain_hr_EFgIftH_RrCyzl5gjemVNg/exported",
                model("model.fren.intgemm.alphas.bin.gz", 23_175_075, 31_561_787, "15f997bc0d13808b0b0fbd0786e684a3c8a52adcd8071844b76123fdacbf2b90"),
                vocab("vocab.fren.spm.gz", 409_706, 814_404, "783abf3abe075afdf8d85d233994bef2c3a064e935ab1bed946820aff6ac002a"),
                list("lex.50.50.fren.s2t.bin.gz", 2_649_934, 4_824_120, "87c6752ea908f5f0347c10ac0cf7d80d9c2f4f20c81c90168f3e8230b56d4440")),
            pack("en", "fr", "en-fr/retrain_hr_NLIxDbE1TBGyOTI-zwZagw/exported",
                model("model.enfr.intgemm.alphas.bin.gz", 23_045_432, 31_561_787, "6322e296d4fecfe395a8d5723da4ec37ecbe6d7613bb1dfcf4b28e2a47498b68"),
                vocab("vocab.enfr.spm.gz", 409_706, 814_404, "783abf3abe075afdf8d85d233994bef2c3a064e935ab1bed946820aff6ac002a"),
                list("lex.50.50.enfr.s2t.bin.gz", 2_297_334, 4_372_936, "2585ed98d3af0bc949865aedeb390493d591f56870814376e73e4144c41ed059")),
            pack("de", "en", "de-en/retrain_hr2_WZOW24i4QJmIib61LeHfwg/exported",
                model("model.deen.intgemm.alphas.bin.gz", 22_403_755, 31_561_787, "3e6f7c2c2425d10824797270b382bee718ff34af2cab9308841c82ca46dc6f20"),
                vocab("vocab.deen.spm.gz", 413_879, 810_073, "69f730becafa48e3bb2c244eab66456877c08959a02f2bd5519b5a3088b62f9c"),
                list("lex.50.50.deen.s2t.bin.gz", 2_626_658, 4_945_796, "113b98460468360cca68c042e1cddf49c4e1931cbb975ed04349c9a3bd607010")),
            pack("en", "de", "en-de/retrain_hr_fix_names_SCgGhxUPQ2WAECHLRtzrMg/exported",
                model("model.ende.intgemm.alphas.bin.gz", 22_992_073, 31_561_787, "8df29d9494d19f47fd5d97c6a73474c6f657e9f81c1a607c431d02befdf3810f"),
                vocab("vocab.ende.spm.gz", 413_879, 810_073, "69f730becafa48e3bb2c244eab66456877c08959a02f2bd5519b5a3088b62f9c"),
                list("lex.50.50.ende.s2t.bin.gz", 2_314_750, 4_347_672, "7ed39f1cffbd68a27ddf05bbfe068de2060f1d7e69f1a20e27ae923551dd7393")),
            pack("ru", "en", "ru-en/next26_RSpwfHrcSUC_rKTnhOEXzw/exported",
                model("model.ruen.intgemm.alphas.bin.gz", 22_805_722, 31_561_787, "aa0efa194b3dbd2da129ba0b8db8ef139126cb0914e57072f62061294746f1e2"),
                vocab("vocab.ruen.spm.gz", 441_622, 952_371, "de8af5f87e231ee4016cec4bb482e6b584cb1ca34dcb624fc7b8398f25bb35df"),
                list("lex.50.50.ruen.s2t.bin.gz", 2_139_703, 4_397_908, "c944e753f298bbdf6506388de7257fb48cbd12c83e2807e2c284fc323771895b")),
            pack("en", "ru", "en-ru/retrain_base-memory_KJ23-iDVTcymG1ZldWY17w/exported",
                model("model.enru.intgemm.alphas.bin.gz", 21_988_864, 31_561_787, "184cb5cda528eeefc0f75f5d0035d787b71d74af135e3c5608d01ae02ecfb920"),
                vocab("vocab.enru.spm.gz", 419_005, 904_455, "56ee63e14e8cb926c394242adc3ed7cc602644c3d33058cff2ce2959d52a6258"),
                list("lex.50.50.enru.s2t.bin.gz", 1_378_563, 2_774_540, "4d91839726b960e70b6d05c53d0cffd16262832b1c0e1ea99d66f412dcc6a239")),
            pack("ar", "en", "ar-en/retrain_base-memory_X9fDxFreTOCslPKzb1CXTg/exported",
                model("model.aren.intgemm.alphas.bin.gz", 23_224_456, 31_561_787, "7b7af0282dc5f4d8805b9a298c2fa828967e3f09ca10f1942ebeea0b2cfc12fa"),
                vocab("vocab.aren.spm.gz", 416_700, 860_035, "51b4ee3f828d10015464523d0b4f5a6c086b0b2a9bde716a581001cf6c260366"),
                list("lex.50.50.aren.s2t.bin.gz", 2_259_861, 4_627_200, "4b45f14dbea40d368093a13563fc1ca48457ee70c1291c82b206f3baff210081")),
            pack("en", "ar", "en-ar/retrain_base-memory_G3CmhwG_TZext3cys-udHg/exported",
                model("model.enar.intgemm.alphas.bin.gz", 22_857_819, 31_561_787, "ae659d7045fc2e5d6ba50583586a5d94ee4358d92c019847e37b57a0e627faa8"),
                vocab("vocab.enar.spm.gz", 418_930, 863_591, "8d93c54aa5e2044c416ec680b5ff9af0227bd698521666e8b1a1ea1b041fbae8"),
                list("lex.50.50.enar.s2t.bin.gz", 1_639_219, 3_139_692, "2b7194817c5dd9225ca90c0d908cc92e1d6d1f45625781a5feb037ac568d6a61")),
            pack("it", "en", "it-en/retrain_hr_d1nPDwVeSD6t-HdtWA4xNg/exported",
                model("model.iten.intgemm.alphas.bin.gz", 23_301_774, 31_561_787, "21b70978ce2f3b4da7a06b5de86a09abe3acd30b9eee1b2ebb3582b9bad790bf"),
                vocab("vocab.iten.spm.gz", 407_598, 812_724, "3ef0211d4ae6db21440892f180f2019fe2bfc110a330ffa9d2eca9665e4f2bc5"),
                list("lex.50.50.iten.s2t.bin.gz", 2_532_929, 4_713_616, "0700d6d70b30490e68ff9deca0b45b80310745b491855bde3a13e1692d0cbce1")),
            pack("en", "it", "en-it/retrain_hr_fix_names_GPSr_u8PSmC9fOx1ZDCHoA/exported",
                model("model.enit.intgemm.alphas.bin.gz", 23_892_889, 31_561_787, "248f47568788ecc351da7e5e07064d4153b4f71e011364ae2c931ffeec4d1cc2"),
                vocab("vocab.enit.spm.gz", 407_598, 812_724, "3ef0211d4ae6db21440892f180f2019fe2bfc110a330ffa9d2eca9665e4f2bc5"),
                list("lex.50.50.enit.s2t.bin.gz", 2_209_348, 4_133_192, "8b21914804625b2777dae7fdb636eb78f02a3eb8b7bceaa50f29ac740961da93")),
            pack("nl", "en", "nl-en/retrain_hr_JbTCb42HREGvK8d6aOCjFQ/exported",
                model("model.nlen.intgemm.alphas.bin.gz", 22_647_743, 31_561_787, "ff987741ff15a5d94fff16cbef28f2b0a85a6e9547d982fad60ac09d16d11270"),
                vocab("vocab.nlen.spm.gz", 410_222, 807_708, "c09588ca5662b230ed65bd39a07f58d9f7dd21c3a19e4aeb1bff39bf3b297c56"),
                list("lex.50.50.nlen.s2t.bin.gz", 2_616_098, 4_862_412, "811ac8f9dcbd12706e2d73a7057a7bbe6b9f0607d15170ffe9439977e8229b41")),
            pack("en", "nl", "en-nl/retrain_hr_fix_names_fR8XhBiBQniIbi4I_ebJ2Q/exported",
                model("model.ennl.intgemm.alphas.bin.gz", 23_386_633, 31_561_787, "7e8402da61972dc2fdcf7147c7f1e12f7916a6d9349514ee7a731288357575a9"),
                vocab("vocab.ennl.spm.gz", 410_222, 807_708, "c09588ca5662b230ed65bd39a07f58d9f7dd21c3a19e4aeb1bff39bf3b297c56"),
                list("lex.50.50.ennl.s2t.bin.gz", 2_155_034, 4_030_624, "bb4922718f8ca6d746ad090c0a88110a664dc050ee3f311bce33698b4e1679e9")),
            pack("pl", "en", "pl-en/retrain_hr_HLLa6ZwsSomB0kyBr7Iz6w/exported",
                model("model.plen.intgemm.alphas.bin.gz", 22_630_393, 31_561_787, "06dbab3baa3bbceab746bc6a3bba807878f38536382c03acddf59d3edf3b5d94"),
                vocab("vocab.plen.spm.gz", 413_194, 821_612, "2000f182efa8ce5f69bc3f9e574666b5bc2c0af684eedd32f69d15aa9021ea85"),
                list("lex.50.50.plen.s2t.bin.gz", 2_489_764, 4_964_208, "b295dfefa7022a62e105276e8c39fdfd67bffe588f4fd78583edd4e04ee0cb3b")),
            pack("en", "pl", "en-pl/retrain_hr_fix_names_YmTlfuUsSKCbUp75UXaUuw/exported",
                model("model.enpl.intgemm.alphas.bin.gz", 22_577_447, 31_561_787, "b0b59716bcc8f46b8dc6ab5c32a2732acaad42a5a6d9ae9b472526a1bb0d71d4"),
                vocab("vocab.enpl.spm.gz", 413_194, 821_612, "2000f182efa8ce5f69bc3f9e574666b5bc2c0af684eedd32f69d15aa9021ea85"),
                list("lex.50.50.enpl.s2t.bin.gz", 1_874_327, 3_540_052, "d7d7b364673f633763c9f8f2e8ee9c7a184e92f4086e8b84abe870a2a8dbe5d5")),
            pack("tr", "en", "tr-en/statmt_xxxxxxxxRxSxxxxxxxxxxA/exported",
                model("model.tren.intgemm.alphas.bin.gz", 12_362_908, 17_140_836, "bd18594ac5a7f1d9997e7ea5bd80272082219cf8b1ce604766e4f207eb86abbf"),
                vocab("vocab.tren.spm.gz", 409_060, 811_353, "ed328e589a3ccd70fd3ce7773fc3c01d8b7b18c687464cacf17fd40a8c0daadd"),
                list("lex.50.50.tren.s2t.bin.gz", 2_470_683, 4_662_492, "d3374ab5267a73ee1aa1d926a298bd349426835f40856991ee959bc5cd4f9fce")),
            pack("en", "tr", "en-tr/spring-2024_LiFGeNrEQpKdNlziG2qP_A/exported",
                model("model.entr.intgemm.alphas.bin.gz", 13_159_314, 17_141_051, "ea3cd4ee09de190df265c78d84260e277a9a8a3ddff05eb55d72afe7fc0fdbf4"),
                vocab("vocab.entr.spm.gz", 395_473, 798_793, "a220363d60391f7ce3df8ec9785424dbc00c24d5786d1a4308cf8ca3ed3385c2"),
                list("lex.50.50.entr.s2t.bin.gz", 1_546_258, 3_261_300, "3aba0be842bd4c192659c781e6fdce8eb9b2b1fff29a40d22f75da369d59f46f")),
            pack("uk", "en", "uk-en/spring-2024_WEPBsc-zQWSDn34b5KFscw/exported",
                model("model.uken.intgemm.alphas.bin.gz", 12_677_432, 17_141_051, "2e7b8bc9d2569d8b4ae244e964cdc343a0aa3735cc83ecb664be84a37cb45f48"),
                vocab("vocab.uken.spm.gz", 415_266, 886_410, "8b51480dfc4ca2d7a08d2bfdaa9e57353ca97e6cf3d5f9aba4c0179d3665bfc0"),
                list("lex.50.50.uken.s2t.bin.gz", 1_790_588, 3_914_120, "32b5e0df493671a223cb5cb32430181cbb7fe6b5562c91dbc3d35410d37e5ff6")),
            pack("en", "uk", "en-uk/docmt-vocab_a2OVwdI-Sg-SBZ_0Joqb0w/exported",
                model("model.enuk.intgemm.alphas.bin.gz", 22_864_374, 31_561_787, "ed8bb4a811e1c45a259e91052080d25e5c8b4e2df0e59cb1521c04a57855ef97"),
                vocab("vocab.enuk.spm.gz", 436_850, 922_077, "4dd6a91feff71e745395dcc0d52f885848ca0d843d5f70628ca51b3be1b70b45"),
                list("lex.50.50.enuk.s2t.bin.gz", 1_564_122, 3_054_364, "dbfd4f8dc95da9c575164f7fc95ef00a2fb5f7d9f51b656559f99eeebdb57c87")),
            pack("vi", "en", "vi-en/spring-2024_Nc0SHbrgQaiFt4_FmKBXOA/exported",
                model("model.vien.intgemm.alphas.bin.gz", 12_914_609, 17_141_051, "de4bf2b9ffb4d910e32720ec3a43655fb6f4062ce5219332f824fc1bdca7a5f4"),
                vocab("vocab.vien.spm.gz", 375_643, 757_250, "cb152765d1e71ea3cf96fdb339c764b7201be7b9ab32e20cfebcf16a20fc0939"),
                list("lex.50.50.vien.s2t.bin.gz", 1_887_658, 3_910_184, "3a071ed3d982f6eb6ee116b84067bf70041e4229e43ea65ecb6d7c2796e8851b")),
            pack("en", "vi", "en-vi/test_prompsit_Ep8JhBQ3QRizDT91JVy8KQ/exported",
                model("model.envi.intgemm.alphas.bin.gz", 24_244_705, 31_561_787, "04fa6044593a404c2aa02b3096f203880852df6f8f41e5eb966ed9f2b4366737"),
                vocab("vocab.envi.spm.gz", 400_183, 785_200, "76daa9a49e393e50c865c889290e4dc36e9453e5e1ec9df7b9f3bc39ea782537"),
                list("lex.50.50.envi.s2t.bin.gz", 2_246_027, 4_597_684, "18116817fcd3d24dcdfd97cb57e9e60472800dae3b8a007f6f36d61d645f699c")),
            pack("id", "en", "id-en/spring-2024_Yl0wXq-iQE6G9PpA3AQfcg/exported",
                model("model.iden.intgemm.alphas.bin.gz", 13_010_657, 17_141_051, "eeed3d8c2c78ec7011b31b2419e1d2dfdf2a7cc0ee0dbb1fcd164c934cb5d328"),
                vocab("vocab.iden.spm.gz", 379_859, 772_941, "a2dd1462abd17cccbbf3fefc562131f06b293f8ff6a5efad73ebb0176810d835"),
                list("lex.50.50.iden.s2t.bin.gz", 1_818_222, 4_050_348, "7a543087d4e9c1fe2f6b6f735b5e31aeadab80235e734c0388278722042ee3a2")),
            pack("en", "id", "en-id/spring-2024_bbjDBFoDTNGSUo2if3ET_A/exported",
                model("model.enid.intgemm.alphas.bin.gz", 12_503_257, 17_141_051, "f81f13eef703a4e0650ffc3138a0f4bab7b6c8bfd173ef1b7bda68d16b8bc7e8"),
                vocab("vocab.enid.spm.gz", 379_806, 773_211, "61bc7db24d3b6de638a02a280580a273fe0c942ecbe8a8204b2f81978211db22"),
                list("lex.50.50.enid.s2t.bin.gz", 1_734_565, 3_515_428, "d37f72bcab6e7bc52fd223350f95521b5810bb2486a97275f86077988fced3f4")),
            pack("hi", "en", "hi-en/h1-2025_IcUQD-GbSJWB6WV08oDoEw/exported",
                model("model.hien.intgemm.alphas.bin.gz", 12_752_013, 17_141_051, "c82fd6ed3794b79fb9dde0718a22324502a408a9eca73497b5d0a4b8024ec6de"),
                vocab("vocab.hien.spm.gz", 430_096, 925_436, "9cbc02094ac2ebd75211b3bb6789a9d6fa112ce3c08e897f1645f18b21fbab00"),
                list("lex.50.50.hien.s2t.bin.gz", 2_319_675, 4_605_984, "e789be33dfdb639e98f5cf9eb01aa945ec3c882f68f3c8860389cf846f0112d8")),
            pack("en", "hi", "en-hi/h1-2025_KoJuCNf_Q42R2Bz6j2jlOQ/exported",
                model("model.enhi.intgemm.alphas.bin.gz", 12_736_263, 17_141_051, "18682fa6aa1c1b2f78a6fcbcb354755094d623e65436ef7821720c5213e11a49"),
                vocab("vocab.enhi.spm.gz", 430_026, 925_360, "8017cbf812bae400794c424699b89de90db06ac7a4ca67a420013a9f68b270c1"),
                list("lex.50.50.enhi.s2t.bin.gz", 1_690_062, 3_504_820, "b473f6fe41cdb7c1dbeeb714fc50314feab77b0af2b2da6f7830ee14492dd847")),
        )
    }
}

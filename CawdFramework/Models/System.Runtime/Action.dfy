// The delegate types of .NET whose closures the translation library writes: the action types, System.Action and System.Action<T1, ..., Tn>,
// System.Predicate<T> and System.Comparison<T> (see the Delegate Types and Closures sections of the translation library specification). Invoke
// has no contract and cannot throw.

// System.Action.
trait t_ad92d6ec5ac87dbf extends object
{
    // Invoke.
    method m_90092e5fb861dd4f()
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`1.
trait t_ad3e00a34f703950<T> extends object
{
    // Invoke(`0).
    method m_4eb2de004b439377(p_74380e8a543bc14b: T)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`2.
trait t_ad2f4896bc535abb<T1, T2> extends object
{
    // Invoke(`0,`1).
    method m_b284b656878a326b(p_a51ce2d2ee38a532: T1, p_ed4357678b3d2222: T2)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`3.
trait t_04c0f9da9f7a0655<T1, T2, T3> extends object
{
    // Invoke(`0,`1,`2).
    method m_390cb86fb780a5c6(p_29b29fc5eb58eae9: T1, p_dde8f7647b0fbcb2: T2, p_d9f5b08bd6a79566: T3)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`4.
trait t_8a70ee537ab11a1f<T1, T2, T3, T4> extends object
{
    // Invoke(`0,`1,`2,`3).
    method m_153d7e667540fe4c(p_2a3d947067f48d91: T1, p_8b7b1877a0a54cd8: T2, p_127bbfe178895e57: T3, p_35a6ea0a34cc2b65: T4)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`5.
trait t_d8bcfe69916b2889<T1, T2, T3, T4, T5> extends object
{
    // Invoke(`0,`1,`2,`3,`4).
    method m_160db24632d59f41(p_eee3f86c53a3458e: T1, p_c2f46d6daf6c3cb0: T2, p_aaaed094b8997fd8: T3, p_976bc3c1fe1ca28e: T4, p_7057a0fc584c072f: T5)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`6.
trait t_2e2aadd082ca4559<T1, T2, T3, T4, T5, T6> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5).
    method m_4c8016fca14e33e4(p_23d04398583cb83f: T1, p_a893867151ed20e4: T2, p_d994438a6faf21cf: T3, p_918db97927c4af71: T4, p_02a1245a3f718623: T5, p_0ebb8286fc7c617d: T6)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`7.
trait t_cc9dd5a6a2005e28<T1, T2, T3, T4, T5, T6, T7> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6).
    method m_277e88087eff0de2(p_11d94165d2def8d0: T1, p_ff5947c1e0eb27ae: T2, p_c8d33fd5b0b252cc: T3, p_3839d617131a4b8f: T4, p_59bf2b6e06a2f91f: T5, p_5f6ce111bdc26771: T6, p_293f6ac7231dd178: T7)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`8.
trait t_cc42c00519f6fe15<T1, T2, T3, T4, T5, T6, T7, T8> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7).
    method m_c0a050b87db48a2e(p_1ea9a830d9e24717: T1, p_1048eb24c186128a: T2, p_6639817efed7bb47: T3, p_21b220c5cd0eb7a1: T4, p_b26305d592c02322: T5, p_a8c2409e50cc848e: T6, p_5d1d12c4f68452f1: T7, p_69ab3530fa7c0775: T8)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`9.
trait t_9689bf72a7bd04bd<T1, T2, T3, T4, T5, T6, T7, T8, T9> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8).
    method m_e7c1bac162ac2d59(p_11e14db3bbc3047f: T1, p_deda140fe754bbdf: T2, p_0b74afd14e7f8e1a: T3, p_8ea93a470571a79c: T4, p_959aa015e64e8be4: T5, p_38f9c888fb3f518e: T6, p_7203f5b843a34d0a: T7, p_6afb5b630bb2720f: T8, p_663b329718738d84: T9)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`10.
trait t_0ff81cac72e5097b<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9).
    method m_f74b3e45f1a594c5(p_1fe7bc135b10858d: T1, p_80a4c1a88ff66671: T2, p_b9a72e18c7124aea: T3, p_85960954c2e46d6c: T4, p_4a54e0d1618e51c9: T5, p_083b948f0bb50ff6: T6, p_9a1975228614e371: T7, p_eff09fc129fb7d67: T8, p_3ed5994835488567: T9, p_4a52770a4a773044: T10)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`11.
trait t_db01b8fd22b38a75<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9,`10).
    method m_d01ac89df5b5dbce(p_1cb4b5edbba601da: T1, p_43c2317ba35a8a1f: T2, p_7f9139e43041ceb9: T3, p_d9d4d5d91f3f998a: T4, p_03c73af6b4a6d979: T5, p_46c5c5e13f787494: T6, p_cc020a5ac4e3dee3: T7, p_a23b5da197575e84: T8, p_1917e6dae60ae384: T9, p_cf4480f2b3be88b1: T10, p_5022e003b85da577: T11)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`12.
trait t_8ad8174b855312fd<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9,`10,`11).
    method m_58acc9188531ab2b(p_3a9d9d67bbfc82bc: T1, p_580c95062b6ae8e2: T2, p_38c8a5721584b01c: T3, p_72347f23579058fd: T4, p_ed33ad7f7ad44942: T5, p_8540151ebabace1a: T6, p_6814b9c811cfed6e: T7, p_1d95d6ed491a2ab2: T8, p_f4b9c5558904684e: T9, p_39adafc30e718a8c: T10, p_87c2adafa8ea463b: T11, p_43a236aab15dc6f0: T12)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`13.
trait t_1aaa468df61b45b4<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9,`10,`11,`12).
    method m_34c2312f5d528556(p_d5abbd1ad21e9919: T1, p_bddfd77973a42e04: T2, p_edcf14d4c24b29a3: T3, p_364ccf7b4f40d524: T4, p_ecda8b62ad60f032: T5, p_46441b8b9f39188c: T6, p_11e9705386ef6f17: T7, p_44519ffdd6f5bc8b: T8, p_9d6f72b0b24cb2e5: T9, p_9f1ecddbd417ffc0: T10, p_fc99430b29af67e3: T11, p_c345474040ca0297: T12, p_2a1b805041067111: T13)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`14.
trait t_bda87602b51d581e<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9,`10,`11,`12,`13).
    method m_4efd10cae9657242(p_de726a258c16d5c9: T1, p_2076952794575b56: T2, p_74d929675810e40b: T3, p_5fc21b6456abd24d: T4, p_670f427ee107b087: T5, p_1225d89f0cca26e9: T6, p_d8d133937c4b9b66: T7, p_bf8dc6dbff8c78ea: T8, p_94c464021e81d277: T9, p_109c96fd3310d9c4: T10, p_ba2953aa9cb80cdb: T11, p_5c3a05e6794f0fae: T12, p_52d6fe7fd59efcd6: T13, p_023ee0025c8a043b: T14)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`15.
trait t_7c72370c6a90561e<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9,`10,`11,`12,`13,`14).
    method m_784ec287e49d8a88(p_71d19ff26665b064: T1, p_cc21e838bdcb424b: T2, p_54d1486222b14fcf: T3, p_9298c08b643be873: T4, p_92d1ae9d0e86a4ff: T5, p_4673ebf4f7a8e058: T6, p_b9784848fe446e4c: T7, p_6e073e9edb4d8c42: T8, p_14abebfde6e165f3: T9, p_e24d3ec97b78deae: T10, p_b016e2c76c843344: T11, p_564f02e35246f241: T12, p_4d192f14c2f26d45: T13, p_65489274ac2c586d: T14, p_9e6c5993db9711ce: T15)
        modifies (iset o: object {:nowarn} | true)
}

// System.Action`16.
trait t_6fc915d646cae416<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16> extends object
{
    // Invoke(`0,`1,`2,`3,`4,`5,`6,`7,`8,`9,`10,`11,`12,`13,`14,`15).
    method m_e6390d02d252e25d(p_b99733b5e206084c: T1, p_ce7907b76a78bcf3: T2, p_9f6edef4c3d617be: T3, p_1cd43e58228edb07: T4, p_d1638f6de15cc041: T5, p_18cca20d66ddfdd6: T6, p_555995cb39e5a733: T7, p_6a74e48a993f69c4: T8, p_ebbc32bc54f238e1: T9, p_0e348993ae847002: T10, p_ff4aee332de89e8c: T11, p_83de8d8b3d03a907: T12, p_f263bc942ec8a29b: T13, p_3b7f52f3d0f78d53: T14, p_13cb45a8a39d757b: T15, p_c81bda89df1e5b6f: T16)
        modifies (iset o: object {:nowarn} | true)
}

// System.Predicate`1, whose closures the translation library writes as for the action types. Invoke has no contract and cannot throw.
trait t_0e807f29ee2bfd35<T> extends object
{
    // Invoke(`0).
    method m_4eb2de004b439377(p_22cf0f19bbcf1f98: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// System.Comparison`1, as System.Predicate`1.
trait t_93d5b3d46ff65ac7<T> extends object
{
    // Invoke(`0,`0).
    method m_47306d62954639ed(p_aa9b8324c4f40f7b: T, p_ce398bd705cfe7d1: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
}

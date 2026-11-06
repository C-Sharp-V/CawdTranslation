// System.Threading.Monitor, a static class whose methods take an object, which the translation library supports only for the lock statement (see the Lock
// Statement section of the translation library specification).
trait t_c08a46f01b952836 extends object
{
    // Enter(System.Object).
    static method {:axiom} m_60faa2ec764f7fd7(obj: object)
        modifies (iset o: object {:nowarn} | true)

    // Exit(System.Object).
    static method {:axiom} m_8c010a6c902d6c91(obj: object)
        modifies (iset o: object {:nowarn} | true)
}

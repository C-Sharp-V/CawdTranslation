// System.Array: only its static methods that the translated code calls are declared. Arrays are Dafny arrays, which are not objects of this trait (see the
// Arrays section of the translation library specification).
trait t_13b77f61aff0e299 extends object
{
    // TrueForAll``1(``0[],System.Predicate{``0}): true for an empty array. Invoke is a method, so the elements for which the predicate is true cannot be
    // stated. The predicate is assumed not to change the array, as for List<T>.TrueForAll.
    static method {:axiom} m_d98fbd79bb343236<T>(items: array<T>, matchPredicate: t_0e807f29ee2bfd35<T>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures items[..] == old(items[..])
        ensures items.Length == 0 ==> result
}

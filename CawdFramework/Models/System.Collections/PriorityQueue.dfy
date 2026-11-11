// System.Collections.Generic.PriorityQueue<TElement, TPriority>.UnorderedItemsCollection: the elements of a priority queue with their priorities, in an
// order that is not specified. PriorityQueue<TElement, TPriority> itself is not a collection.
trait t_532288ddd281ceef<TElement, TPriority> extends object, i_47b64351a3ef8fb7<(TElement, TPriority)>
{
    function Elements(): BoundedSeq<(TElement, TPriority)>
        reads this

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_532288ddd281ceef<TElement, TPriority> extends t_532288ddd281ceef<TElement, TPriority>
{
    function {:axiom} Elements(): BoundedSeq<(TElement, TPriority)>
        reads this
}

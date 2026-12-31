namespace CSharpV.Cawd.Framework.Test;

using NUnit.Framework;

// These tests translate methods whose postconditions use the helpers on objects, IsUnmodified, ModifiesOnly and IsNew, and verify them with Dafny. Each class is
// a separate case, and all those with the same expected result are in one program, so that Dafny runs once for all of them.
[TestFixture]
internal class ObjectHelperEndToEndTest
{
    private const string Types = """
        public class Customer
        {
            public int Age;

            public string Name { get; set; } = string.Empty;
        }

        public class Order(int quantity, Customer buyer)
        {
            public int Quantity { get; set; } = quantity;

            public int Field;

            public Customer Buyer { get; } = buyer;
        }

        public class Logger
        {
            public int Count;

            public int Total { get; set; }
        }
        """;

    private const string ProvedCases = """
        public static class OrderExtensions
        {
            extension(Order order)
            {
                /// <nothrow/>
                /// <postcondition condition="Proof.IsUnmodified(order)"/>
                public int GetTotal(Logger log)
                {
                    log.Total = 1;
                    return order.Quantity;
                }

                /// <nothrow/>
                /// <postcondition condition="Proof.ModifiesOnly(order)"/>
                public void Clear() => order.Quantity = 0;
            }
        }

        public static class CallsExtensions
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(order)"/>
            public static int Read(Order order, Logger log) => order.GetTotal(log);

            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(order)"/>
            public static int ReadStatic(Order order, Logger log) => OrderExtensions.GetTotal(order, log);

            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(order)"/>
            public static void Reset(Order order)
            {
                order.Clear();
                OrderExtensions.Clear(order);
            }
        }

        public static class ReadsInLoop
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static int Sum(List<Order> orders, Logger log)
            {
                int s = 0;
                foreach (Order Item in orders)
                {
                    log.Count = Item.Quantity;
                    log.Total = 3;
                    if (Item.Quantity > 0) s = 1;
                }
                return s;
            }
        }

        public static class FillsNewList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static List<int> Get(List<Order> orders)
            {
                List<int> r = new();
                foreach (Order Item in orders) r.Add(Item.Quantity);
                return r;
            }
        }

        public static class CallsUnmodified
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders, Logger log)
            {
                log.Count = 1;
            }

            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void B(List<Order> orders, Logger log)
            {
                A(orders, log);
                A(orders, log);
                Order o = new(1, new Customer());
                o.Quantity = 2;
            }
        }

        public static class KeepsDeepValue
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders, Logger log)
            {
                log.Count = 1;
            }

            /// <nothrow/>
            /// <precondition condition="orders.Count &gt; 0 &amp;&amp; orders[0].Buyer.Age == 5" cref="System.ArgumentException"/>
            /// <postcondition condition="orders.Count &gt; 0 &amp;&amp; orders[0].Buyer.Age == 5"/>
            public static void C(List<Order> orders, Logger log)
            {
                A(orders, log);
            }
        }

        public static class ModifiesListAndElement
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders, order)"/>
            public static void A(List<Order> orders, Order order)
            {
                orders.Add(order);
                order.Quantity = 3;
                order.Field = 4;
            }
        }

        public static class ModifiesNothing
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly()"/>
            public static Order A(Customer c)
            {
                Order o = new(1, c);
                o.Quantity = 5;
                return o;
            }
        }

        public static class ModifiesElementsOfList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders.Content)"/>
            public static void A(List<Order> orders)
            {
                foreach (Order Item in orders) Item.Quantity = 0;
            }
        }

        public static class ModifiesElementsOfArray
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders.Content)"/>
            public static void A(Order[] orders)
            {
                for (int i = 0; i < orders.Length; i++) orders[i].Quantity = 0;
            }
        }

        public static class KeepsOthers
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders)"/>
            public static void A(List<Order> orders)
            {
                orders.Clear();
            }

            /// <nothrow/>
            /// <precondition condition="order.Quantity == 2 &amp;&amp; log.Count == 1 &amp;&amp; other != orders &amp;&amp; other.Count == 7" cref="System.ArgumentException"/>
            /// <postcondition condition="order.Quantity == 2 &amp;&amp; log.Count == 1 &amp;&amp; other.Count == 7"/>
            public static void C(List<Order> orders, List<Order> other, Order order, Logger log)
            {
                A(orders);
            }
        }

        public static class FillsSpan
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(span)"/>
            public static void A(Span<int> span)
            {
                for (int i = 0; i < span.Length; i++) span[i] = 0;
            }
        }

        public static class KeepsRestOfArray
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(span)"/>
            public static void A(Span<int> span)
            {
                for (int i = 0; i < span.Length; i++) span[i] = 0;
            }

            /// <nothrow/>
            /// <precondition condition="a.Length == 5 &amp;&amp; a[0] == 3 &amp;&amp; b != a &amp;&amp; b.Length == 5 &amp;&amp; b[2] == 4" cref="System.ArgumentException"/>
            /// <postcondition condition="a[0] == 3 &amp;&amp; b[2] == 4"/>
            public static void C(int[] a, int[] b)
            {
                A(a.AsSpan(1, 3));
            }
        }

        public static class CreatesList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsNew(result)"/>
            /// <postcondition condition="Proof.ModifiesOnly()"/>
            public static List<int> A()
            {
                List<int> r = new();
                r.Add(1);
                return r;
            }

            /// <nothrow/>
            /// <precondition condition="b.Count == 1" cref="System.ArgumentException"/>
            /// <postcondition condition="b.Count == 1"/>
            public static void C(List<int> b)
            {
                List<int> n = A();
                n.Add(3);
            }
        }

        public static class KeepsOtherTypes
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders.Content)"/>
            public static void A(List<Order> orders)
            {
                foreach (Order Item in orders) Item.Quantity = 0;
            }

            /// <nothrow/>
            /// <precondition condition="order.Buyer.Age == 1 &amp;&amp; log.Count == 1 &amp;&amp; orders.Count == 7" cref="System.ArgumentException"/>
            /// <postcondition condition="order.Buyer.Age == 1 &amp;&amp; log.Count == 1 &amp;&amp; orders.Count == 7"/>
            public static void C(List<Order> orders, Order order, Logger log)
            {
                A(orders);
            }
        }

        public static class KeepsOrderNotInList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders.Content)"/>
            public static void A(List<Order> orders)
            {
                foreach (Order Item in orders) Item.Quantity = 0;
            }

            /// <nothrow/>
            /// <precondition condition="order.Quantity == 2 &amp;&amp; orders.All(x => x != order)" cref="System.ArgumentException"/>
            /// <postcondition condition="order.Quantity == 2"/>
            public static void C(List<Order> orders, Order order)
            {
                A(orders);
            }
        }

        public static class ListsTuple
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly((orders, order), log)"/>
            public static void A(List<Order> orders, Order order, Logger log)
            {
                orders.Clear();
                order.Field = 2;
                log.Total = 1;
            }
        }

        public static class ReadsInNestedLoop
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static int A(List<Order> orders, int[] a, Logger log)
            {
                int s = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    foreach (Order Item in orders)
                    {
                        log.Count = a[i];
                    }
                    a[i] = 0;
                }
                return s;
            }
        }

        public static class FillsNewDictionary
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static Dictionary<int, int> A(List<Order> orders)
            {
                Dictionary<int, int> d = new();
                foreach (Order Item in orders) d[Item.Quantity] = 1;
                HashSet<int> h = new();
                foreach (Order Item in orders) h.Add(Item.Field);
                return d;
            }
        }

        public static class ReadsInterface
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(items)"/>
            public static List<int> A(IReadOnlyList<Order> items)
            {
                List<int> r = new();
                for (int i = 0; i < 3; i++) r.Add(i);
                return r;
            }
        }

        public static class KeepsTypeWithoutModel
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(b)"/>
            public static void A(System.Collections.BitArray b, Logger log)
            {
                log.Count = 1;
            }
        }
        """;

    // One method of each class doesn't do what a postcondition states, or relies on what is not known.
    private const string RefusedCases = """
        public static class MayBeInList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders.Content)"/>
            public static void A(List<Order> orders)
            {
                foreach (Order Item in orders) Item.Quantity = 0;
            }

            /// <nothrow/>
            /// <precondition condition="order.Quantity == 2" cref="System.ArgumentException"/>
            /// <postcondition condition="order.Quantity == 2"/>
            public static void C(List<Order> orders, Order order)
            {
                A(orders);
            }
        }

        public static class ChangesElement
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders)
            {
                if (orders.Count > 0) orders[0].Quantity = 1;
            }
        }

        public static class ChangesDeepObject
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders)
            {
                if (orders.Count > 0) orders[0].Buyer.Age = 1;
            }
        }

        public static class ChangesList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders)
            {
                orders.Clear();
            }
        }

        public static class ChangesObjectOfSameType
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders, Customer c)
            {
                c.Name = "x";
            }
        }

        public static class CallsWithoutPostcondition
        {
            /// <nothrow/>
            public static void Z(Logger log)
            {
                log.Count = 1;
            }

            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            public static void A(List<Order> orders, Logger log)
            {
                Z(log);
            }
        }

        public static class ChangesObjectNotListed
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders)"/>
            public static void A(List<Order> orders, Order order)
            {
                order.Field = 3;
            }
        }

        public static class ChangesAddedObject
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders, orders.Content)"/>
            public static void A(List<Order> orders, Order order)
            {
                orders.Add(order);
                order.Quantity = 1;
            }
        }

        public static class MayBeSameList
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(orders)"/>
            public static void A(List<Order> orders)
            {
                orders.Clear();
            }

            /// <nothrow/>
            /// <precondition condition="other.Count == 7" cref="System.ArgumentException"/>
            /// <postcondition condition="other.Count == 7"/>
            public static void C(List<Order> orders, List<Order> other)
            {
                A(orders);
            }
        }

        public static class KeepsRangeOfSpan
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.ModifiesOnly(span)"/>
            public static void A(Span<int> span)
            {
                for (int i = 0; i < span.Length; i++) span[i] = 0;
            }

            /// <nothrow/>
            /// <precondition condition="a.Length == 5 &amp;&amp; a[2] == 3" cref="System.ArgumentException"/>
            /// <postcondition condition="a[2] == 3"/>
            public static void C(int[] a)
            {
                A(a.AsSpan(1, 3));
            }
        }

        public static class ReturnsArgument
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsNew(result)"/>
            public static List<int> A(List<int> a)
            {
                return a;
            }
        }

        // The axioms on the types don't contradict each other.
        public static class ProvesContradiction
        {
            /// <nothrow/>
            /// <postcondition condition="Proof.IsUnmodified(orders)"/>
            /// <postcondition condition="1 == 2"/>
            public static void A(List<Order> orders, Order[] array, int[] numbers, Logger log, IReadOnlyList<Order> items, Customer c)
            {
                log.Count = 1;

                List<int> CountList = new();
                Dictionary<int, Order> OrderTable = new();
                Customer[] Customers = [c];

                CountList.Add(numbers.Length);
                OrderTable.Clear();

                int Total = array.Length + items.Count + c.Age + Customers.Length;
            }
        }
        """;

    [Test]
    [Category("Collections")]
    public void TestProved()
        => HelperCases.CheckProved(Types, ProvedCases);

    [Test]
    [Category("Collections")]
    public void TestRefused()
        => HelperCases.CheckRefused(Types, RefusedCases, count: 12);

    [Test]
    public void TestTranslation()
        => HelperCases.CheckTranslated(Types, ProvedCases, ["ghost var fr_1 := ", "label fl_1: {}", "| old@fl_1(allocated(o)) && o != fr_1 :: unchanged@fl_1(o);", "| old@fl_1(allocated(o)) :: unchanged@fl_1(o);"]);
}

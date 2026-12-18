using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;

internal sealed class Answers : UserControl
{
    sealed class Topic
    {
        internal readonly string Group, Title, Keywords, Answer, Example;
        internal Topic(string group, string title, string keywords, string answer, string example)
        {
            Group = group; Title = title; Keywords = keywords; Answer = answer; Example = example;
        }
        public override string ToString() { return Title; }
    }

    const string Py = "Python", Ds = "DSA", Net = "Networks";
    static readonly Topic[] Library = {
        new Topic(Py,"List vs tuple","lists tuples mutable लिस्ट टपल",
            "A list lets you add, remove or replace items. A tuple fixes the sequence of references after creation. A mutable object inside a tuple can still change.",
            "names = ['Asha']\r\nnames.append('Ravi')\r\npoint = (4, 9)"),
        new Topic(Py,"Dictionary lookup","dictionary dictionaries dict keys get डिक्शनरी",
            "A dictionary maps unique hashable keys to values. Use get when a missing key has a sensible default. Indexing a missing key raises KeyError.",
            "marks = {'Ravi': 83}\r\nmarks.get('Asha', 0)   # 0"),
        new Topic(Py,"Sets and duplicates","set unique duplicate remove सेट",
            "A set stores distinct hashable values. It does not promise insertion order. To remove duplicates while preserving order, use dictionary keys.",
            "list(dict.fromkeys([3, 1, 3]))   # [3, 1]"),
        new Topic(Py,"Range and loops","for range stop loop iteration लूप",
            "range(start, stop, step) excludes stop. With a negative step it counts down. A zero step raises ValueError.",
            "list(range(5, 0, -2))   # [5, 3, 1]"),
        new Topic(Py,"List comprehensions","comprehension filter squares even",
            "A comprehension creates a list by evaluating an expression for each item that passes an optional condition.",
            "[x*x for x in range(6) if x % 2 == 0]\r\n# [0, 4, 16]"),
        new Topic(Py,"Exceptions","exception try except error handling",
            "Catch the specific failure you can handle. Keep the try block small so unrelated programming errors remain visible.",
            "try:\r\n    count = int('two')\r\nexcept ValueError:\r\n    count = 0"),
        new Topic(Ds,"Binary search","binary search sorted bisect बाइनरी सर्च",
            "In a sorted array, compare the middle item to the target and discard the half that cannot contain it. Each step halves the search space. Time is O(log n).",
            "Find 7 in [1, 3, 5, 7, 9]. Start at 5, keep [7, 9], then find 7."),
        new Topic(Ds,"Stack vs queue","stack queue stacks queues fifo lifo स्टैक क्यू",
            "A stack removes the newest item first. A queue removes the oldest first. In Python use list.pop() for a stack and deque.popleft() for a queue.",
            "Add A then B. The stack returns B first. The queue returns A first."),
        new Topic(Ds,"Heap and heapify","heap minheap maxheap priority heapify हीप",
            "In a min-heap each parent is at most its children. The root is the minimum. Building the heap from the last parent upward takes O(n).",
            "For zero-based index i, children are 2*i + 1 and 2*i + 2. Check each bound before comparing."),
        new Topic(Ds,"BFS vs DFS","graph traversal bfs dfs breadth depth",
            "BFS visits graph layers using a queue and finds shortest paths by edge count in unweighted graphs. DFS explores one branch using a stack or recursion. Track visited vertices in cyclic graphs.",
            "With adjacency lists, each traversal takes O(V + E) over the whole graph."),
        new Topic(Ds,"Recursion","recursive recursion base case रिकर्शन",
            "A recursive function needs a stopping case and a smaller subproblem at every step. Deep recursion can exhaust the call stack.",
            "For n >= 0, factorial(0) = 1. For n > 0, factorial(n) = n * factorial(n - 1)."),
        new Topic(Ds,"Big O notation","complexity big o time space asymptotic",
            "Big O is an asymptotic upper bound. Specify the input size and which resource you measure. Constant factors can still matter for small inputs.",
            "Scanning n items takes O(n) time. Comparing every pair takes O(n²) time."),
        new Topic(Net,"TCP vs UDP","tcp udp transport टीसीपी यूडीपी",
            "TCP provides an ordered byte stream with retransmission. UDP carries datagrams without guaranteeing delivery or order. Applications may add their own reliability.",
            "A late audio packet may be less useful than the next one. A file transfer needs all bytes."),
        new Topic(Net,"DNS lookup","dns domain name system डीएनएस",
            "DNS resolves names to records. An A record maps a name to IPv4. AAAA maps it to IPv6. Cached records can be reused until their lifetime expires.",
            "A browser can look up example.org before opening a connection."),
        new Topic(Net,"LAN vs WAN","wifi wi fi lan wan local internet नेटवर्क",
            "A LAN connects nearby devices under a local network. A WAN connects separate networks. Two laptops on different home routers usually communicate over the Internet.",
            "Being in the same city does not put the laptops on the same LAN."),
        new Topic(Net,"Latency vs bandwidth","ping latency delay bandwidth lag लेटेंसी",
            "Latency measures delay. Bandwidth measures how much data a connection can carry per second. High bandwidth does not guarantee quick reactions.",
            "A 100 Mbps link can still have a 150 ms round trip."),
        new Topic(Net,"Jitter and packet loss","jitter packet loss choppy audio",
            "Jitter is variation in packet arrival times. Loss means packets never arrive. A jitter buffer can smooth uneven delivery at the cost of extra delay.",
            "If a call breaks up on Wi-Fi, compare it with a wired connection before changing settings."),
        new Topic(Net,"IP address vs port","ip address port socket आईपी",
            "An IP address identifies a network endpoint. A transport port helps deliver data to the right service on that endpoint. TCP and UDP have separate port spaces.",
            "HTTPS commonly uses port 443. A port number alone does not establish trust.")
    };

    static readonly HashSet<string> Noise = new HashSet<string>(
        "a an are the what is how does do can i you me in of on to vs and or explain difference between please tell about क्या है समझाओ और में".Split(' '));
    static IEnumerable<string> Words(string value)
    {
        return Regex.Split(value.ToLowerInvariant(), @"[^\p{L}\p{M}\p{N}]+").Where(w => w.Length > 0);
    }
    static Topic[] Find(string query, string group)
    {
        var terms = Words(query).Where(w => !Noise.Contains(w)).Distinct().ToArray();
        return Library.Where(t => group == "All" || group == t.Group).Select(t => {
            var words = Words(t.Group + " " + t.Title + " " + t.Keywords).ToArray();
            int score = terms.Count(term => words.Any(word => word == term ||
                (term.Length >= 3 && word.StartsWith(term, StringComparison.Ordinal))));
            return new { Topic = t, Score = score };
        }).Where(x => terms.Length == 0 || x.Score > 0)
          .OrderByDescending(x => x.Score).Select(x => x.Topic).ToArray();
    }

    readonly TextBox query = new TextBox { Dock = DockStyle.Fill, AccessibleName = "Search topics", MaxLength = 120 };
    readonly ComboBox group = new ComboBox { Dock = DockStyle.Fill, AccessibleName = "Subject", DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ListBox matches = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Matching topics", IntegralHeight = false, BorderStyle = BorderStyle.None };
    readonly TextBox detail = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        BackColor = Color.White, BorderStyle = BorderStyle.None, AccessibleName = "Explanation and example" };
    readonly Label count = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };

    internal Answers()
    {
        Dock = DockStyle.Fill;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Padding = new Padding(14) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        foreach (int size in new [] { 55, 36, 34, 36, 64 })
            grid.RowStyles.Add(new RowStyle(grid.RowStyles.Count < 3 ? SizeType.Absolute : SizeType.Percent, size));
        var hint = new Label { Text = "Search the offline library  ·  Ctrl+F\r\nTry binary search, DNS or स्टैक. These are written answers, not AI.", Dock = DockStyle.Fill };
        group.Items.AddRange(new object[] { "All", Py, Ds, Net });
        group.SelectedIndex = 0;
        grid.Controls.Add(hint,0,0); grid.SetColumnSpan(hint,2);
        grid.Controls.Add(query,0,1); grid.Controls.Add(group,1,1);
        grid.Controls.Add(count,0,2); grid.SetColumnSpan(count,2);
        grid.Controls.Add(matches,0,3); grid.SetColumnSpan(matches,2);
        grid.Controls.Add(detail,0,4); grid.SetColumnSpan(detail,2);
        Controls.Add(grid);
        matches.SelectedIndexChanged += delegate {
            var t = matches.SelectedItem as Topic;
            if (t != null) detail.Text = t.Group + "   /   " + t.Title + "\r\n\r\n" + t.Answer + "\r\n\r\nExample\r\n" + t.Example;
        };
        query.TextChanged += delegate { RefreshTopics(); };
        group.SelectedIndexChanged += delegate { RefreshTopics(); };
        RefreshTopics();
    }

    internal void SearchFocus() { query.Focus(); query.SelectAll(); }

    void RefreshTopics()
    {
        var results = Find(query.Text, group.Text);
        matches.BeginUpdate();
        try {
            matches.Items.Clear();
            matches.Items.AddRange(results);
            count.Text = results.Length + " matches   ·   Offline";
            if (results.Length > 0) matches.SelectedIndex = 0;
            else detail.Text = "No matching topic. Try a shorter keyword or choose All. Nothing was sent.";
        } finally { matches.EndUpdate(); }
    }

    internal static bool Check()
    {
        using (var view = new Answers()) {
            view.query.Text = "DNS";
            if (!view.detail.Text.Contains("AAAA")) return false;
            view.group.SelectedIndex = 1;
            if (view.matches.Items.Count != 0 || !view.detail.Text.Contains("No matching")) return false;
            return Library.Length == 18 && Find("binary search", Ds).First().Title == "Binary search"
                && Find("स्टैक क्या है", "All").First().Title == "Stack vs queue"
                && Find("unknownxyz", "All").Length == 0 && Find("", Net).Length == 6;
        }
    }
}

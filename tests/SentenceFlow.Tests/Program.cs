using SentenceFlow;

int failures = 0;

void Sentences(string name, string input, params string[] expected)
{
    var actual = TextSegmenter.Parse(input).Paragraphs.SelectMany(p => p.Sentences).ToArray();
    if (actual.SequenceEqual(expected))
    {
        Console.WriteLine($"PASS  {name}");
        return;
    }

    failures++;
    Console.WriteLine($"FAIL  {name}");
    Console.WriteLine($"      expected ({expected.Length}): {string.Join(" | ", expected)}");
    Console.WriteLine($"      actual   ({actual.Length}): {string.Join(" | ", actual)}");
}

void Paragraphs(string name, string input, params int[] expectedSentenceCounts)
{
    var actual = TextSegmenter.Parse(input).Paragraphs.Select(p => p.Sentences.Count).ToArray();
    if (actual.SequenceEqual(expectedSentenceCounts))
    {
        Console.WriteLine($"PASS  {name}");
        return;
    }

    failures++;
    Console.WriteLine($"FAIL  {name}");
    Console.WriteLine($"      expected: [{string.Join(", ", expectedSentenceCounts)}]");
    Console.WriteLine($"      actual:   [{string.Join(", ", actual)}]");
}

Sentences("basic enders", "Hello world. This is next! Is it? Yes.", "Hello world.", "This is next!", "Is it?", "Yes.");
Sentences("commas do not split", "Although it rained, we went out; it was fun, and we stayed dry.", "Although it rained, we went out; it was fun, and we stayed dry.");
Sentences("titles", "Dr. Smith met Mr. Jones and Mrs. Smith. They left with Prof. Lee.", "Dr. Smith met Mr. Jones and Mrs. Smith.", "They left with Prof. Lee.");
Sentences("company lower", "Acme Inc. announced record profits. The market cheered.", "Acme Inc. announced record profits.", "The market cheered.");
Sentences("company upper", "She works at Acme Inc. She loves it.", "She works at Acme Inc.", "She loves it.");
Sentences("street starter", "He lives on Main St. The bakery is nearby.", "He lives on Main St.", "The bakery is nearby.");
Sentences("saint city", "They visited St. Louis last summer. It was hot.", "They visited St. Louis last summer.", "It was hot.");
Sentences("US Supreme", "The U.S. Supreme Court ruled. The U.S. economy grew.", "The U.S. Supreme Court ruled.", "The U.S. economy grew.");
Sentences("US starter", "I live in the U.S. It is huge.", "I live in the U.S.", "It is huge.");
Sentences("PhD", "She has a Ph.D. in physics. Her brother has a Ph.D. too.", "She has a Ph.D. in physics.", "Her brother has a Ph.D. too.");
Sentences("initials", "J. K. Rowling wrote it. A. B. Smith edited it.", "J. K. Rowling wrote it.", "A. B. Smith edited it.");
Sentences("am/pm", "The meeting is at 9 a.m. on Monday. It ends at 5 p.m.", "The meeting is at 9 a.m. on Monday.", "It ends at 5 p.m.");
Sentences("am starter", "We arrived at 9 a.m. She was already there.", "We arrived at 9 a.m.", "She was already there.");
Sentences("decimals", "Use 3.14 for pi. It is irrational.", "Use 3.14 for pi.", "It is irrational.");
Sentences("urls", "Visit example.com today. It helps.", "Visit example.com today.", "It helps.");
Sentences("figures", "See Fig. 2 for details. Then continue.", "See Fig. 2 for details.", "Then continue.");
Sentences("number abbreviation", "No. 5 is missing. No. It is here.", "No. 5 is missing.", "No.", "It is here.");
Sentences("etc", "Bring pens, paper, etc. Next, find a seat.", "Bring pens, paper, etc.", "Next, find a seat.");
Sentences("suffix", "Martin Luther King Jr. was born in 1929. He changed history.", "Martin Luther King Jr. was born in 1929.", "He changed history.");
Sentences("suffix starter", "The speaker was John Smith Jr. The crowd applauded.", "The speaker was John Smith Jr.", "The crowd applauded.");
Sentences("eg ie", "Use a short word, e.g. cat, or a longer one, i.e. elephant. Next.", "Use a short word, e.g. cat, or a longer one, i.e. elephant.", "Next.");
Sentences("quotes tag", "\"Stop!\" she shouted. \"Why?\" He shrugged.", "\"Stop!\" she shouted.", "\"Why?\"", "He shrugged.");
Sentences("quotes upper", "\"Hello.\" She smiled.", "\"Hello.\"", "She smiled.");
Sentences("quotes lower", "\"Hello.\" she said softly.", "\"Hello.\" she said softly.");
Sentences("ellipsis", "I think... maybe later. Wait... What? Fine.", "I think... maybe later.", "Wait...", "What?", "Fine.");
Sentences("interrobang", "What?! Really! Yes...", "What?!", "Really!", "Yes...");
Sentences("unicode ellipsis", "I think\u2026 maybe later. Wait\u2026 What? Fine.", "I think\u2026 maybe later.", "Wait\u2026", "What?", "Fine.");
Sentences("paperback years", "It was 1999. 2000 was even stranger.", "It was 1999.", "2000 was even stranger.");
Sentences("cjk", "今天天气很好。我们去公园吧！好的。", "今天天气很好。", "我们去公园吧！", "好的。");
Sentences("cjk quotes", "“你好。”他说。“再见！”", "“你好。”", "他说。", "“再见！”");
Sentences("crlf and whitespace", "  First   sentence.\r\nSecond\tone?  ", "First sentence.", "Second one?");
Sentences("no final punctuation", "This is a fragment", "This is a fragment");
Paragraphs("blank lines make paragraphs", "First para line one\ncontinues here. Second sentence.\n\nNext paragraph. Two.\n\n\nThird.", 2, 2, 1);
Paragraphs("no blank lines: line per paragraph", "First line.\nSecond line. Two sentences.\nThird", 1, 2, 1);
Paragraphs("whitespace-only ignored", "  \n\n  \n\nOne.  \n\n   \n\nTwo.", 1, 1);
Paragraphs("empty input", "   \n  ", Array.Empty<int>());

// ---- Overlong paragraphs flow into page-sized paragraphs so text can never run off the page ----
string normalParagraph = string.Join(" ", Enumerable.Range(1, 12).Select(i => $"Sentence number {i} is here."));
var normalParagraphDoc = TextSegmenter.Parse(normalParagraph);
Check("ordinary paragraph is left whole", normalParagraphDoc.Paragraphs.Count == 1,
    $"chars={normalParagraph.Length} paragraphs={normalParagraphDoc.Paragraphs.Count}");

string scriptLine = string.Join(" ", Enumerable.Range(1, 220).Select(i => $"Line {i}: the quick brown fox jumps over the lazy dog."));
var scriptDoc = TextSegmenter.Parse(scriptLine);
Check("overlong single-line paragraph flows into page-sized paragraphs",
    scriptDoc.TotalSentences == 220 && scriptDoc.Paragraphs.Count > 10 &&
    scriptDoc.Paragraphs.All(p => p.Text.Length <= 600),
    $"sentences={scriptDoc.TotalSentences} paragraphs={scriptDoc.Paragraphs.Count} longest={scriptDoc.Paragraphs.Max(p => p.Text.Length)}");
Check("flowed paragraphs keep every sentence in order",
    scriptDoc.Paragraphs.SelectMany(p => p.Sentences).SequenceEqual(
        Enumerable.Range(1, 220).Select(i => $"Line {i}: the quick brown fox jumps over the lazy dog.")));
Check("flowed paragraphs join back to the original text",
    string.Join(" ", scriptDoc.Paragraphs.Select(p => p.Text)) == scriptLine);
var locatedMid = scriptDoc.LocateSentence(100);
Check("LocateSentence finds a sentence across flowed paragraphs",
    scriptDoc.LocateSentence(0) == (0, 0) &&
    scriptDoc.SentencesBeforeParagraph(locatedMid.ParagraphIndex) + locatedMid.SentenceIndex == 100 &&
    scriptDoc.LocateSentence(scriptDoc.TotalSentences - 1) ==
        (scriptDoc.Paragraphs.Count - 1, scriptDoc.Paragraphs[^1].Sentences.Count - 1));

string wall = string.Join(" ", Enumerable.Repeat("word", 700));
var wallDoc = TextSegmenter.Parse(wall);
Check("unpunctuated wall of text is broken into page-sized sentences",
    wallDoc.Paragraphs.Count > 1 && wallDoc.TotalSentences > 1 &&
    wallDoc.Paragraphs.All(p => p.Text.Length <= 600),
    $"sentences={wallDoc.TotalSentences} paragraphs={wallDoc.Paragraphs.Count} longest={wallDoc.Paragraphs.Max(p => p.Text.Length)}");
Check("wall of text keeps all its words in order",
    string.Join(" ", wallDoc.Paragraphs.Select(p => p.Text)) == wall);

var locateDoc = TextSegmenter.Parse("One. Two. Three.\n\nFour. Five.");
Check("LocateSentence maps document-wide sentence indexes",
    locateDoc.LocateSentence(2) == (0, 2) && locateDoc.LocateSentence(3) == (1, 0) &&
    locateDoc.LocateSentence(4) == (1, 1) && locateDoc.LocateSentence(99) == (1, 1));

var doc = TextSegmenter.Parse("One two three. Four five.\n\nSix seven.");
if (doc.Paragraphs.Count == 2 && doc.TotalSentences == 3 && doc.TotalWords == 7)
{
    Console.WriteLine("PASS  document stats");
}
else
{
    failures++;
    Console.WriteLine($"FAIL  document stats: paragraphs={doc.Paragraphs.Count}, sentences={doc.TotalSentences}, words={doc.TotalWords}");
}

void Check(string name, bool ok, string? detail = null)
{
    if (ok)
    {
        Console.WriteLine($"PASS  {name}");
        return;
    }

    failures++;
    Console.WriteLine($"FAIL  {name}{(detail is null ? string.Empty : ": " + detail)}");
}

// ---- Chapters ----
Check("heading: arabic", TextSegmenter.IsChapterHeading("Chapter 12", out _));
Check("heading: title with colon", TextSegmenter.IsChapterHeading("Chapter 3: The Storm", out _));
Check("heading: roman", TextSegmenter.IsChapterHeading("Chapter IV", out _));
Check("heading: number word", TextSegmenter.IsChapterHeading("Chapter One", out _));
Check("heading: hyphenated number word", TextSegmenter.IsChapterHeading("Chapter Twenty-One: Homecoming", out _));
Check("not heading: hyphenated non-number", !TextSegmenter.IsChapterHeading("Chapter non-fiction", out _));
Check("heading: dash title", TextSegmenter.IsChapterHeading("Chapter 7 - Aftermath", out _));
Check("heading: prologue", TextSegmenter.IsChapterHeading("Prologue", out _));
Check("heading: epilogue", TextSegmenter.IsChapterHeading("Epilogue.", out _));
Check("not heading: prose about chapter books", !TextSegmenter.IsChapterHeading("Chapter books are fun.", out _));
Check("not heading: sentence starting with Chapter 1", !TextSegmenter.IsChapterHeading("Chapter 1 was my favourite.", out _));
Check("not heading: lowercase roman-like word", !TextSegmenter.IsChapterHeading("Chapter mix", out _));
Check("not heading: Chapters plural", !TextSegmenter.IsChapterHeading("Chapters are long.", out _));
Check("not heading: prologue in prose", !TextSegmenter.IsChapterHeading("Prologue to the story is here.", out _));
Check("not heading: long paragraph", !TextSegmenter.IsChapterHeading(
    "Chapter 1 of this very long paragraph goes on and on with lots of extra words that make it read like ordinary narrative prose instead of a heading.", out _));

string book = "A short preface.\n\nChapter 1\n\nFirst chapter text. Another sentence.\n\n" +
              "Chapter 2: The Storm\n\nThe storm arrived. It stayed.\n\n" +
              "Chapter III - Aftermath\n\nCalm returned.";
var bookDoc = TextSegmenter.Parse(book);
Check("chapters counted", bookDoc.TotalChapters == 3, $"got {bookDoc.TotalChapters}");
Check("chapter headings recorded",
    bookDoc.Chapters.Select(c => c.Heading).SequenceEqual(new[] { "Chapter 1", "Chapter 2: The Storm", "Chapter III - Aftermath" }),
    string.Join(" | ", bookDoc.Chapters.Select(c => c.Heading)));
Check("chapter ranges (opening text joins chapter 1)",
    bookDoc.Chapters.Select(c => (c.StartParagraph, c.EndParagraph)).SequenceEqual(new[] { (0, 3), (3, 5), (5, 7) }),
    string.Join(" ", bookDoc.Chapters.Select(c => $"{c.StartParagraph}-{c.EndParagraph}")));
Check("chapter lookup per paragraph",
    bookDoc.ChapterIndexForParagraph(0) == 0 && bookDoc.ChapterIndexForParagraph(2) == 0 &&
    bookDoc.ChapterIndexForParagraph(3) == 1 && bookDoc.ChapterIndexForParagraph(4) == 1 &&
    bookDoc.ChapterIndexForParagraph(5) == 2 && bookDoc.ChapterIndexForParagraph(6) == 2,
    string.Join(",", Enumerable.Range(0, 7).Select(bookDoc.ChapterIndexForParagraph)));
Check("chapter sentence spans",
    bookDoc.SentencesInChapter(0) == 4 && bookDoc.SentencesInChapter(1) == 3 && bookDoc.SentencesInChapter(2) == 2 &&
    bookDoc.FirstSentenceIndexInChapter(1) == 4 && bookDoc.FirstSentenceIndexInChapter(2) == 7,
    $"{bookDoc.SentencesInChapter(0)}/{bookDoc.SentencesInChapter(1)}/{bookDoc.SentencesInChapter(2)} first {bookDoc.FirstSentenceIndexInChapter(1)}/{bookDoc.FirstSentenceIndexInChapter(2)}");

var prologueDoc = TextSegmenter.Parse("Prologue\n\nIt began.\n\nChapter 1\n\nLater.");
Check("prologue counts as a chapter",
    prologueDoc.TotalChapters == 2 && prologueDoc.Chapters[0].Heading == "Prologue" &&
    prologueDoc.Chapters[1].StartParagraph == 2 && prologueDoc.Chapters[1].Heading == "Chapter 1",
    string.Join(" | ", prologueDoc.Chapters.Select(c => $"{c.Heading}@{c.StartParagraph}")));

var plainDoc = TextSegmenter.Parse("Chapter books are fun. Chapter 1 was my favourite.\n\nChapters are long.\n\nNo headings at all.");
Check("no chapters in plain prose",
    plainDoc.TotalChapters == 0 && !plainDoc.HasChapters && plainDoc.ChapterIndexForParagraph(0) == -1,
    $"chapters={plainDoc.TotalChapters}");

var emptyDoc = TextSegmenter.Parse("   ");
Check("no chapters in empty text", emptyDoc.TotalChapters == 0 && emptyDoc.ChapterIndexForParagraph(0) == -1);

Console.WriteLine();
Console.WriteLine(failures == 0 ? "All tests passed." : $"{failures} test(s) failed.");
return failures == 0 ? 0 : 1;

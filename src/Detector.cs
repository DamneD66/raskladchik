// Определитель языка: словари + модель частот сочетаний букв (триграммы).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Raskladchik
{
    public enum Lang { En, Ru }

    public static class KeyMap
    {
        // Буквенные клавиши в порядке: латиница (US) и кириллица (ЙЦУКЕН) на тех же местах.
        public const string EnLower = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`";
        public const string RuLower = "йцукенгшщзхъфывапролджэячсмитьбюё";
        public const string EnUpper = "QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>~";
        public const string RuUpper = "ЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮЁ";

        static readonly Dictionary<char, char> en2ru = new Dictionary<char, char>();
        static readonly Dictionary<char, char> ru2en = new Dictionary<char, char>();
        static KeyMap()
        {
            for (int i = 0; i < EnLower.Length; i++)
            {
                en2ru[EnLower[i]] = RuLower[i]; en2ru[EnUpper[i]] = RuUpper[i];
                ru2en[RuLower[i]] = EnLower[i]; ru2en[RuUpper[i]] = EnUpper[i];
            }
            // В русской раскладке клавиша "/" даёт "." и ","
            ru2en['.'] = '/'; ru2en[','] = '?'; ru2en['"'] = '@'; ru2en['№'] = '#'; ru2en[';'] = '$'; ru2en[':'] = '^'; ru2en['?'] = '&';
            en2ru['/'] = '.'; en2ru['?'] = ','; en2ru['@'] = '"'; en2ru['#'] = '№'; en2ru['$'] = ';'; en2ru['^'] = ':'; en2ru['&'] = '?';
            en2ru['|'] = '/';  ru2en['/'] = '|';
        }
        public static string Convert(string s, Lang from)
        {
            var map = from == Lang.En ? en2ru : ru2en;
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) { char r; sb.Append(map.TryGetValue(c, out r) ? r : c); }
            return sb.ToString();
        }
        // Угадать, в какой раскладке набран произвольный текст (для перевода выделенного).
        public static Lang Guess(string s)
        {
            int ru = 0, en = 0;
            foreach (char c in s)
            {
                if ((c >= 'а' && c <= 'я') || (c >= 'А' && c <= 'Я') || c == 'ё' || c == 'Ё') ru++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) en++;
            }
            return ru > en ? Lang.Ru : Lang.En;
        }
    }

    public class LangModel
    {
        public readonly Lang Lang;
        readonly Dictionary<string, int> words = new Dictionary<string, int>();
        readonly Dictionary<string, double> tri = new Dictionary<string, double>();
        readonly Dictionary<string, double> bi = new Dictionary<string, double>();
        readonly Dictionary<char, double> uni = new Dictionary<char, double>();
        double total = 1, uniTotal = 0;
        readonly string alphabet;

        public LangModel(Lang lang, Stream gz)
        {
            Lang = lang;
            alphabet = lang == Lang.Ru ? "абвгдеёжзийклмнопрстуфхцчшщъыьэюя-" : "abcdefghijklmnopqrstuvwxyz'-";
            using (var z = new GZipStream(gz, CompressionMode.Decompress))
            using (var r = new StreamReader(z, Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    int sp = line.IndexOf(' ');
                    if (sp <= 0) continue;
                    if (line.StartsWith("#total")) { total = double.Parse(line.Substring(sp + 1)); continue; }
                    string w = line.Substring(0, sp);
                    int c = int.Parse(line.Substring(sp + 1));
                    if (!words.ContainsKey(w)) words[w] = c;
                    double wt = 1 + Math.Log10(c);
                    string p = "^^" + w + "$";
                    for (int i = 2; i < p.Length; i++)
                    {
                        Add(tri, p.Substring(i - 2, 3), wt);
                        Add(bi, p.Substring(i - 1, 2), wt);
                        double u; uni.TryGetValue(p[i], out u); uni[p[i]] = u + wt; uniTotal += wt;
                    }
                }
            }
            // Нормируем: делим счётчик триграммы на счётчик её начала (биграммы-контекста).
            ctxTri = new Dictionary<string, double>();
            foreach (var kv in tri) Add(ctxTri, kv.Key.Substring(0, 2), kv.Value);
            ctxBi = new Dictionary<char, double>();
            foreach (var kv in bi) { double u; ctxBi.TryGetValue(kv.Key[0], out u); ctxBi[kv.Key[0]] = u + kv.Value; }
        }
        Dictionary<string, double> ctxTri; Dictionary<char, double> ctxBi;
        static void Add(Dictionary<string, double> d, string k, double v) { double o; d.TryGetValue(k, out o); d[k] = o + v; }

        public bool Contains(string w) { return words.ContainsKey(w); }
        // Десятичный логарифм частоты слова или null, если слова нет в словаре.
        public double? LogFreq(string w)
        {
            int c; if (!words.TryGetValue(w, out c)) return null;
            return Math.Log10(c / total);
        }
        // Средний натуральный логарифм вероятности на одну букву (чем больше, тем "естественнее" слово).
        public double Ngram(string w)
        {
            string p = "^^" + w + "$";
            double sum = 0;
            for (int i = 2; i < p.Length; i++)
            {
                char ch = p[i];
                if (ch != '$' && alphabet.IndexOf(ch) < 0) { sum += -14; continue; }
                double t, ct, b, cb, u;
                tri.TryGetValue(p.Substring(i - 2, 3), out t); ctxTri.TryGetValue(p.Substring(i - 2, 2), out ct);
                bi.TryGetValue(p.Substring(i - 1, 2), out b); ctxBi.TryGetValue(p[i - 1], out cb);
                uni.TryGetValue(ch, out u);
                double pt = ct > 0 ? t / ct : 0, pb = cb > 0 ? b / cb : 0, pu = u / uniTotal;
                double prob = 0.75 * pt + 0.2 * pb + 0.049 * pu + 0.001 / 40;
                sum += Math.Log(prob);
            }
            return sum / (p.Length - 2);
        }
    }

    public class Detector
    {
        public readonly LangModel En, Ru;
        public Detector(LangModel en, LangModel ru) { En = en; Ru = ru; }
        LangModel M(Lang l) { return l == Lang.En ? En : Ru; }

        static string Core(string s, Lang l)
        {
            int a = 0, b = s.Length;
            Func<char, bool> isL = l == Lang.En
                ? (Func<char, bool>)(c => c >= 'a' && c <= 'z')
                : (c => (c >= 'а' && c <= 'я') || c == 'ё');
            while (a < b && !isL(s[a])) a++;
            while (b > a && !isL(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        public string LastReason = "";

        /// <summary>Нужно ли переделать слово, набранное в раскладке cur.</summary>
        public bool ShouldConvert(string typed, Lang cur, ICollection<string> exceptions)
        {
            return ShouldConvert(typed, cur, KeyMap.Convert(typed, cur), exceptions);
        }

        /// <param name="typed">что видно на экране (раскладка cur)</param>
        /// <param name="other">то же нажатие клавиш в другой раскладке</param>
        public bool ShouldConvert(string typed, Lang cur, string other, ICollection<string> exceptions)
        {
            Lang alt = cur == Lang.En ? Lang.Ru : Lang.En;
            string lowCur = typed.ToLowerInvariant();
            string lowAlt = other.ToLowerInvariant();
            if (exceptions != null && (exceptions.Contains(lowCur) || exceptions.Contains(lowAlt))) { LastReason = "исключение"; return false; }
            string c = Core(lowCur, cur), a = Core(lowAlt, alt);
            // Для русского слова все символы клавиш — буквы, поэтому ядро должно совпадать по длине со словом.
            if (alt == Lang.Ru && a.Length != lowAlt.Length) { LastReason = "мусор"; return false; }
            if (a.Length < 2) { LastReason = "коротко"; return false; }
            // Английский вариант: знаки препинания допустимы только в конце (не больше одного) — иначе это не слово.
            if (alt == Lang.En && lowAlt.Length - a.Length > 1) { LastReason = "много знаков"; return false; }
            if (alt == Lang.En && a.Length != lowAlt.Length && a.Length < 3) { LastReason = "коротко"; return false; }
            // Слова с цифрами/странными символами не трогаем.
            var mc = M(cur); var ma = M(alt);
            double? cf = mc.LogFreq(c), af = ma.LogFreq(a);
            double cn = c.Length > 0 ? mc.Ngram(c) : -14, an = ma.Ngram(a);
            // Английское слово не начинается с , . ; [ ] ` — значит, это скорее русская буква (б, ю, ж, х, ъ, ё).
            if (cur == Lang.En && lowCur.Length > 0 && ",.;[]`<>{}:~".IndexOf(lowCur[0]) >= 0) { cf = null; cn -= 1.0; }
            LastReason = string.Format("cur={0} cf={1:0.0} cn={2:0.00} alt={3} af={4:0.0} an={5:0.00}", c, cf, cn, a, af, an);
            if (c == "" ) return af != null || an > -2.6;
            if (cf != null)
            {
                if (af == null) return false;
                double need = a.Length <= 3 ? 2.0 : 3.5;
                return af.Value - cf.Value >= need;
            }
            if (af != null)
            {
                if (a.Length == 2) return af.Value > -4.5 && an - cn > 1.0;
                if (a.Length == 3) return af.Value > -6.5 && an - cn > 0.3 + Math.Max(0, -af.Value - 3) * 0.25;
                return an - cn > 0.4;
            }
            if (a.Length < 4) return false;
            return an - cn > 1.0 && cn < -2.9;
        }
    }
}

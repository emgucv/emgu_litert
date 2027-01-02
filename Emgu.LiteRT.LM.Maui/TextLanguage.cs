//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Chat;

namespace Emgu.LiteRT.LM.Maui
{
    /// <summary>
    /// The language of a text, as a two-letter code ("es", "zh"), or null when it isn't known. A script check
    /// (<see cref="ReplySpeechText.DetectScriptLanguage"/>) settles Chinese, Japanese, Korean, Russian, Arabic and the other
    /// non-Latin scripts; Latin script - Spanish, French, German, English... - which it can't tell apart, goes to
    /// <see cref="IdentifyLatin"/> if the app set it, else to Apple's NaturalLanguage recognizer on iOS and Mac Catalyst, or
    /// Windows' own identifier (Extended Linguistic Services) weighed with the user's Windows languages - nothing to ship
    /// either way. Android has no built-in identifier: an app can set <see cref="IdentifyLatin"/> to e.g. ML Kit's language
    /// identification. <see cref="TextToSpeechReplySpeaker"/> uses it to choose a voice.
    /// </summary>
    public static class TextLanguage
    {
        /// <summary>
        /// Identifies Latin-script text's language (a language tag such as "es" or "zh-Latn", or null if unsure) instead of the
        /// platform; or null.
        /// </summary>
        public static Func<string, Task<string>> IdentifyLatin { get; set; }

        /// <summary>The text's language as a two-letter code, or null when it isn't known.</summary>
        /// <param name="text">The text</param>
        /// <returns>The two-letter code, or null when the text is empty or its language isn't known</returns>
        public static async Task<string> DetectAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            string script = ReplySpeechText.DetectScriptLanguage(text);
            if (script != null)
                return script;
            Func<string, Task<string>> identify = IdentifyLatin;
            if (identify != null)
            {
                try
                {
                    return ReplySpeechText.TwoLetterLanguage(await identify(text));
                }
                catch (Exception)
                {
                    return null; // The voice falls back to the device's default.
                }
            }
#if IOS || MACCATALYST
            return DetectWithApple(text);
#elif WINDOWS
            return DetectWithWindows(text);
#else
            return null;
#endif
        }

#if WINDOWS
        // Windows' own language identifier (Extended Linguistic Services, in Windows since 7: nothing to ship), whose ranked
        // guesses are weighed with the user's Windows languages (ReplySpeechText.ChooseLanguage). 0.1-0.2 ms a message.
        private static readonly object ElsLock = new object();
        private static IntPtr _elsService;
        private static bool _elsMissing;

        private static string DetectWithWindows(string text)
        {
            try
            {
                List<string> ranked = new List<string>();
                lock (ElsLock)
                {
                    if (_elsMissing)
                        return null;
                    if (_elsService == IntPtr.Zero)
                    {
                        IntPtr guid = System.Runtime.InteropServices.Marshal.AllocHGlobal(16); // kept with the service
                        System.Runtime.InteropServices.Marshal.StructureToPtr(new Guid("CF7E00B1-909B-4D95-A8F4-611F7C377702"), guid, false); // ELS_GUID_LANGUAGE_DETECTION
                        var options = new ElsEnumOptions { Size = (IntPtr)System.Runtime.InteropServices.Marshal.SizeOf<ElsEnumOptions>(), Guid = guid };
                        if (MappingGetServices(ref options, out _elsService, out uint count) != 0 || count == 0 || _elsService == IntPtr.Zero)
                        {
                            _elsMissing = true;
                            return null;
                        }
                    }
                    var bag = new ElsPropertyBag { Size = (IntPtr)System.Runtime.InteropServices.Marshal.SizeOf<ElsPropertyBag>() };
                    if (MappingRecognizeText(_elsService, text, (uint)text.Length, 0, IntPtr.Zero, ref bag) != 0)
                        return null;
                    try
                    {
                        if (bag.RangesCount > 0)
                        {
                            // The range's data is a list of language tags, best first, each ending in a 0 and the list in another.
                            ElsDataRange range = System.Runtime.InteropServices.Marshal.PtrToStructure<ElsDataRange>(bag.Ranges);
                            IntPtr tag = range.Data;
                            for (int i = 0; i < 16 && tag != IntPtr.Zero; i++)
                            {
                                string s = System.Runtime.InteropServices.Marshal.PtrToStringUni(tag);
                                if (string.IsNullOrEmpty(s))
                                    break;
                                ranked.Add(s);
                                tag += (s.Length + 1) * 2;
                            }
                        }
                    }
                    finally
                    {
                        MappingFreePropertyBag(ref bag);
                    }
                }
                return ReplySpeechText.ChooseLanguage(ranked, UserLanguages());
            }
            catch (Exception)
            {
                return null; // The voice falls back to the device's default.
            }
        }

        // The user's Windows display languages, and the app's UI culture.
        private static IEnumerable<string> UserLanguages()
        {
            var languages = new List<string>();
            try
            {
                languages.AddRange(global::Windows.System.UserProfile.GlobalizationPreferences.Languages);
            }
            catch (Exception)
            {
            }
            languages.Add(System.Globalization.CultureInfo.CurrentUICulture.Name);
            return languages;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ElsEnumOptions
        {
            public IntPtr Size;
            public IntPtr Category, InputLanguage, OutputLanguage, InputScript, OutputScript, InputContentType, OutputContentType;
            public IntPtr Guid;
            public uint Flags;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ElsPropertyBag
        {
            public IntPtr Size;
            public IntPtr Ranges;
            public uint RangesCount;
            public IntPtr ServiceData;
            public uint ServiceDataSize;
            public IntPtr CallerData;
            public uint CallerDataSize;
            public IntPtr Context;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ElsDataRange
        {
            public uint StartIndex, EndIndex;
            public IntPtr Description;
            public uint DescriptionLength;
            public IntPtr Data;
            public uint DataSize;
            public IntPtr ContentType, ActionIds;
            public uint ActionsCount;
            public IntPtr ActionDisplayNames;
        }

        [System.Runtime.InteropServices.DllImport("elscore.dll")]
        private static extern int MappingGetServices(ref ElsEnumOptions options, out IntPtr services, out uint count);

        [System.Runtime.InteropServices.DllImport("elscore.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int MappingRecognizeText(IntPtr service, string text, uint length, uint index, IntPtr options, ref ElsPropertyBag bag);

        [System.Runtime.InteropServices.DllImport("elscore.dll")]
        private static extern int MappingFreePropertyBag(ref ElsPropertyBag bag);
#endif

#if IOS || MACCATALYST
        // Apple's NaturalLanguage recognizer: the likeliest language if it is at least 60% sure.
        private static string DetectWithApple(string text)
        {
            try
            {
                using var recognizer = new NaturalLanguage.NLLanguageRecognizer();
                recognizer.Process(text);
                var best = recognizer.GetNativeLanguageHypotheses(1);
                foreach (var pair in best)
                    if (pair.Value is Foundation.NSNumber probability && probability.DoubleValue >= 0.6)
                        return ReplySpeechText.TwoLetterLanguage(pair.Key.ToString());
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }
#endif
    }
}

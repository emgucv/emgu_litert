//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------


using Emgu.LiteRT.LM.Maui;
using Emgu.LiteRT.Models.CV.Maui;
using Microsoft.Extensions.Logging;

namespace Maui.Demo.Lite;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			// The chat controls' handlers: ChatPromptEditor's on Mac Catalyst (Enter sends), InlineVideoView's.
			.UseLiteRtChat()
			// The live camera preview's handler on iOS (the frames through a display layer).
			.UseLiveCamera()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
				fonts.AddFont("Inter-Light.ttf", "InterLight");
				fonts.AddFont("Inter-Regular.ttf", "InterRegular");
				fonts.AddFont("Inter-SemiBold.ttf", "InterSemiBold");
				fonts.AddFont("InterDisplay-ExtraBold.ttf", "InterDisplayExtraBold");
				fonts.AddFont("MaterialSymbolsOutlined.ttf", "MaterialSymbols");
			});

#if DEBUG
		builder.Logging.AddDebug();
#endif

		// Entries marked Theme.BorderlessEntry (the home page's search field) sit inside their own rounded pill: no native border.
		Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("Borderless", (handler, view) =>
		{
			if (view is Entry e && e.ClassId == Theme.BorderlessEntry)
			{
#if IOS || MACCATALYST
				handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None;
				handler.PlatformView.BackgroundColor = UIKit.UIColor.Clear;
#elif ANDROID
				handler.PlatformView.Background = null;
#elif WINDOWS
				handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
#endif
			}
		});

#if ANDROID
        // Latin-script languages for the reading voice and the translations: ML Kit (Emgu.LiteRT.LM.Maui uses Apple's recognizer on iOS and Mac Catalyst).
        TextLanguage.IdentifyLatin = MlKitLanguage.IdentifyAsync;
#endif

		// Scheduled tasks' runs (Chat/LiteRtLmChatPage.cs): before anything else, since a task's alarm can start the app's process.
		LiteRtLmChatPage.ConfigureScheduledTasks();

		return builder.Build();
	}
}

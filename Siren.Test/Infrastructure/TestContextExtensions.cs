using System.Reflection;
using System.Text.Json;
using Bunit;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.Extensions.DependencyInjection;
using Mythetech.Editor;
using Siren.Components.Http;
using Siren.Components.Settings;
using Siren.Components.Variables;

namespace Siren.Test.Infrastructure
{
    public static class TestContextExtensions
    {
        private const string EditorModule = "http://localhost/_content/Mythetech.Editor/js/mt-editor.js";
        private const string AttachResult = "Mythetech.Editor.Interop.AttachResult";

        public static IRenderedComponent<MudPopoverProvider> AddMudServicesWithPopover(this TestContext context)
        {
            context.Services.AddMudServices();
            context.JSInterop.SetupVoid("mudPopover.initialize", _ => true);
            context.JSInterop.Setup<int>("mudpopoverHelper.countProviders");
            context.JSInterop.SetupVoid("mudPopover.connect", _ => true);
            context.JSInterop.SetupVoid("mudKeyInterceptor.connect", _ => true);

            return context.RenderComponent<MudPopoverProvider>();
        }

        /// <summary>
        /// Registers what the editors need besides the app's own states. Call it before AddMudServicesWithPopover,
        /// which locks service registration.
        /// </summary>
        public static void AddEditors(this TestContext context)
        {
            context.Services.AddMythetechEditor();
            context.Services.AddSingleton<VariableLookup>();
            context.Services.AddSingleton<RequestBodyDocuments>();

            var view = context.JSInterop.SetupModule(EditorModule).SetupModule("createView", _ => true);
            typeof(TestContextExtensions).GetMethod(nameof(AnswerAttach), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(typeof(MtCodeEditor).Assembly.GetType(AttachResult, throwOnError: true)!)
                .Invoke(null, [view]);
        }

        // The editor's result type is internal, and loose mode would answer with a null the real script never returns
        private static void AnswerAttach<TResult>(BunitJSInterop view) =>
            view.Setup<TResult>("attachDocument", _ => true)
                .SetResult(JsonSerializer.Deserialize<TResult>("""{"Reused":false,"ClientId":"view","Version":0}""")!);

        /// <summary>
        /// Registers the request tabs state and the app state built on it, and returns the tabs state so
        /// a test can arrange and assert on it. Call it before AddMudServicesWithPopover.
        /// </summary>
        public static RequestTabsState AddRequestTabs(this TestContext context, SettingsState? settings = null)
        {
            settings ??= TestState.Settings();
            var tabs = TestState.Tabs(settings);

            context.Services.AddSingleton(settings);
            context.Services.AddSingleton(tabs);
            context.Services.AddSingleton(TestState.AppState());

            return tabs;
        }
    }
}


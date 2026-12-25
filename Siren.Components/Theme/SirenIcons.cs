using System;
using MudBlazor;
namespace Siren.Components.Theme
{
    public static class SirenIcons
    {
        public static string Rounded => "material-symbols-rounded/";
        
        public static string Round(string icon) => Rounded + icon;

        public static string Code => Round("code");

        public static string Collections => Round("dashboard_customize");

        public static string Collection => Round("grid_view");

        public static string AddToCollection => Round("new_window");

        public static string AddRequestToCollection => Round("add_box");

        public static string AddCollection => Round("library_add");

        public static string CollectionItemAdded => Round("check_box");

        public static string History => Round("history");

        public static string DeleteHistory => Round("delete_history");

        public static string Variables => Round("dictionary"); 

        public static string LightMode => Round("light_mode");

        public static string DarkMode => Round("dark_mode");

        public static string Close => Round("close");

        public static string CancelEdit => Round("edit_off");

        public static string Back => Round("arrow_back");

        public static string CollapseLeft => Round("chevron_left");

        public static string ExpandRight => Round("chevron_right");

        public static string Filter => Round("filter_list");

        public static string Add => Round("add");

        public static string Refresh => Round("refresh");

        public static string Settings => Round("settings");

        public static string Gears => Round("manufacturing");

        public static string Request => Round("bigtop_updates");

        public static string Response => Round("network_ping");

        public static string Compare => Round("difference");

        public static string PreviousChange => Round("keyboard_arrow_up");

        public static string NextChange => Round("keyboard_arrow_down");

        public static string Empty => Round("hide_source");

        public static string Edit => Round("edit");

        public static string LoadNewTab => Round("open_in_new");

        public static string Load => Round("output");

        public static string Delete => Round("delete");

        public static string Copy => Round("content_copy");
        
        public static string UrlImport => Round("cloud_upload");

        public static string Key => Round("key");

        public static string Value => Round("123");
        
        public static string NoSecrets => Round("key_off");

        public static string Time => Round("more_time");

        public static string JustNow => Round("schedule");

        public static string AppData => Round("database");

        public static string Cookies => Round("cookie"); 

        public static string Format => Round("format_align_left");
        
        public static string FormatIndent => Round("format_indent_increase");
        
        public static string Export => Round("download");

        public static string Auth => Round("security");

        public static string Headers => Round("contract_edit");

        public static string Recent => Round("update");

        public static string UpdateAvailable => Round("system_update");

        public static string Environment => Round("public");

        public static string MoreVert => Round("more_vert");

        public static string Network => Round("network_check");

        public static string About => Round("info");

        public static string Bug => Round("bug_report");

        public static string NotSent => Round("warning");

        public static string GitHub => Icons.Custom.Brands.GitHub;

        public static string Plugins => Round("extension");

        public static string Preview => Round("visibility");

        public static string Search => Round("search");

        public static string Secrets => Round("lock");

        public static string Unlocked => Round("lock_open_right");

        public static string Help => Round("help");

        public static string Fire => Round("local_fire_department");

        public static string Bolt => Round("bolt");

        public static string Trending => Round("trending_up");

        public static string Stats => Round("leaderboard");

        public static string MockServer => Round("dns");

        public static string Home => Round("home");

        public static string Play => Round("play_arrow");

        public static string Stop => Round("stop");

        public static string Pause => Round("pause");

        public static string Save => Round("save");
    }
}

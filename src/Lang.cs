using System;
using System.Globalization;
using System.Windows;

namespace ScreenManagement
{
    /// The app's two languages. Texts in code go through T("English", "Español"); the fixed ones in
    /// ui.xaml use {DynamicResource L.Key} and live in the table below, so they change on the spot.
    public static class Lang
    {
        /// What to use until the person picks one: the language of Windows. Tests set their own.
        internal static string Default = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";
        static volatile bool spanish = Default == "es";

        public static bool Spanish { get { return spanish; } }
        /// "en", "es", or anything else for the default.
        public static void Use(string code) { spanish = (code == "en" || code == "es" ? code : Default) == "es"; }

        public static string T(string english, string spanishText) { return spanish ? spanishText : english; }
        /// The name of a screen that doesn't report one.
        public static string Display(int number) { return T("Display ", "Pantalla ") + number; }
        public static CultureInfo Numbers { get { return spanish ? CultureInfo.CurrentCulture : CultureInfo.InvariantCulture; } }

        public static void Fill(ResourceDictionary r)
        {
            for (int i = 0; i < Texts.GetLength(0); i++) r["L." + Texts[i, 0]] = T(Texts[i, 1], Texts[i, 2]);
        }

        internal static readonly string[,] Texts = {
            // Title bar
            { "Play", "Play", "Jugar" },
            { "Screens", "Displays", "Pantallas" },
            { "Close", "Close", "Cerrar" },
            { "Maximize", "Maximize", "Maximizar" },
            { "Minimize", "Minimize", "Minimizar" },
            { "Language", "Language", "Idioma" },
            // Top left
            { "Remove", "Remove from list", "Quitar de la lista" },
            { "TurnOff", "Turn off this display", "Apagar esta pantalla" },
            { "TurnOffTip", "Windows stops using it until you turn it back on", "Windows deja de usarla hasta que la enciendas otra vez" },
            { "Note", "When you close it, everything goes back to how it was.", "Al cerrarlo, todo vuelve a como estaba." },
            { "Only", "Only move the window", "Solo mover la ventana" },
            { "OnlyTip", "Without changing your main display", "Sin cambiar tu pantalla principal" },
            { "MakePrimary", "Make main", "Hacer principal" },
            { "IsPrimary", "This is your main display", "Es tu pantalla principal" },
            { "PrimaryTip", "Windows opens almost every game there.", "Ahí abre Windows casi todos los juegos." },
            // Above the drawing
            { "Extend", "Extend", "Extender" },
            { "ExtendTip", "Each display shows something different", "Cada pantalla muestra algo distinto" },
            { "Clone", "Duplicate", "Duplicar" },
            { "CloneTip", "They all show the same thing", "Todas muestran lo mismo" },
            { "Alone", "Only this one", "Solo esta" },
            { "AloneTip", "Keeps the selected one on and turns off the rest", "Deja encendida la elegida y apaga las demás" },
            { "TurnOn", "Turn on", "Encender" },
            { "AllOn", "All", "Todas" },
            { "AllOnTip", "Turn on every connected display", "Enciende todas las pantallas conectadas" },
            // Library
            { "Search", "Search games", "Buscar juego" },
            { "Clear", "Clear search", "Borrar búsqueda" },
            { "Recent", "Recent", "Recientes" },
            { "ByName", "A to Z", "A a la Z" },
            { "Add", "Add game", "Agregar juego" },
            { "Games", "Games", "Juegos" },
            { "Drop", "Drop the game to add it", "Suelta el juego para agregarlo" },
            // Displays
            { "Turn", "Orientation", "Orientación" },
            { "Turn0", "Landscape", "Horizontal" },
            { "Turn90", "Portrait", "Vertical" },
            { "Turn180", "Landscape flipped", "Horizontal volteada" },
            { "Turn270", "Portrait flipped", "Vertical volteada" },
            { "Size", "Resolution", "Resolución" },
            { "RateTip", "The most FPS you can see on this display.", "Son el tope de FPS que alcanzas a ver en esta pantalla." },
            { "Zoom", "Text and window size", "Tamaño de letras y ventanas" },
            { "NoZoom", "Windows doesn't allow changing it on this display.", "Windows no deja cambiarlo en esta pantalla." },
            { "Light", "Brightness", "Brillo" },
            { "NoLight", "This monitor can't be adjusted from the PC. Use its buttons.", "Este monitor no deja cambiarlo desde el PC. Usa sus botones." },
            { "Dim", "Dim the taskbar", "Atenuar la barra de tareas" },
            { "DimTip", "Protects OLED displays, where the taskbar can leave a mark. It brightens when you point at it.", "Cuida las pantallas OLED, donde la barra puede dejar marca. Se aclara al pasar el ratón." },
            { "NoHdr", "This display doesn't have it.", "Esta pantalla no lo tiene." },
            { "More", "Night light and more in Windows", "Luz nocturna y más en Windows" },
            { "CloseToast", "Dismiss message", "Cerrar aviso" },
            // Trial.cs
            { "Ask", "Does it look right?", "¿Se ve bien?" },
            { "AskTip", "If you don't answer, everything goes\nback to how it was at zero.", "Si no respondes, al llegar a cero\ntodo vuelve a como estaba." },
            { "AskHelp", "If you don't answer in time, everything goes back to how it was.", "Si no respondes a tiempo, todo vuelve a como estaba." },
            { "Seconds", "Seconds left", "Segundos que quedan" },
            { "Keep", "Keep", "Conservar" },
            { "Undo", "Undo", "Deshacer" } };
    }
}

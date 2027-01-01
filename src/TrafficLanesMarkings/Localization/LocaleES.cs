using System.Collections.Generic;
using Colossal;
using TrafficLanesMarkings.Systems.Infoviews;
using TrafficLanesMarkings.Systems.Prefabs;

namespace TrafficLanesMarkings.Localization
{
    public class LocaleES : IDictionarySource
    {
        private readonly TLMSetting _setting;
        public LocaleES(TLMSetting setting) { _setting = setting; }

        /// <summary>Identificadores bajo los que el juego busca el nombre y la descripción de un tipo de carretera con carril de giro.</summary>
        private static string TurnLaneRoadName(string source) => $"Assets.NAME[{TurnLaneRoadSystem.kPrefix}{source}]";
        private static string TurnLaneRoadDescription(string source) => $"Assets.DESCRIPTION[{TurnLaneRoadSystem.kPrefix}{source}]";

        /// <summary>Identificadores de las vistas de información y las filas de su leyenda.</summary>
        private static string InfoviewName(string view) => $"Infoviews.INFOVIEW[{view}]";
        private static string InfoviewRowName(string row) => $"Infoviews.INFOMODE[{row}]";
        private static string InfoviewRowHint(string row) => $"Infoviews.INFOMODE_TOOLTIP[{row}]";
        private static string InfoviewGradientEnd(string end) => $"Infoviews.LABEL[{end}]";

        private static string WalkRow(int row)
        {
            int[] limits = InfoviewPrefabSystem.kWalkLimitsM;
            if (row == 0) return $"Hasta {limits[0]} m a pie";
            return row < limits.Length ? $"De {limits[row - 1]} a {limits[row]} m a pie" : $"Más de {limits[limits.Length - 1]} m, o sin acceso a pie";
        }

        private const string kWalkHint = "Distancia a pie desde un edificio hasta la parada más cercana por aceras, senderos y pasos de peatones. Cuenta todo tipo de transporte público: autobús, tranvía, tren, metro, barco, ferri y avión, incluidas las paradas sin ninguna línea aún. Las paradas de taxi no cuentan.";

        private const string kTurnLaneRoad = " El carril central es un carril de giro para ambos sentidos: los vehículos se apartan a él y esperan para girar cruzando el tráfico en sentido contrario hacia calles secundarias y accesos a parcelas, mientras el tráfico de detrás continúa circulando.";

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { _setting.GetSettingsLocaleID(), "Traffic, Lanes & Markings" },
                { _setting.GetOptionTabLocaleID(TLMSetting.kSection), "Principal" },

                { _setting.GetOptionGroupLocaleID(TLMSetting.kEdgeGroup), "Línea de borde junto al bordillo" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kParkingGroup), "Marcas de aparcamiento en línea" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kAutoMarkingsGroup), "Marcas viales según normas de tráfico" },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.AutoMarkingsEnabled)), "Pintar marcas según normas de tráfico" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.AutoMarkingsEnabled)),
                    "Pinta lo que exigen las normas de tráfico donde el juego no dibuja nada: una línea de detención en el carril que debe detenerse ante una señal de stop o un semáforo, dientes de tiburón (triángulos de ceda el paso) en el que debe ceder el paso y una línea continua antes de la intersección entre carriles que no permiten cambiar de carril en su interior (solo cuando una política de la ciudad lo permite en el resto). Las líneas de aparcamiento en línea se omiten en el lado de la carretera donde esté prohibido aparcar. Las intersecciones configuradas en modo manual en el editor de marcas viales y aquellas que ya tengan marcas dibujadas a mano no reciben ninguno de estos elementos; las líneas dibujadas a mano prevalecen siempre. Desactivado: las marcas se dibujan como antes. Se aplica al instante." },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kRoadsGroup), "Carreteras" },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.TurnLaneRoadsEnabled)), "Carreteras con carril de giro" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.TurnLaneRoadsEnabled)),
                    "Añade al menú de carreteras vías de dos, cuatro y seis carriles con un carril central de giro, cada una junto a la carretera de la que deriva. Los vehículos de ambos sentidos se apartan a ese carril y esperan allí para girar hacia calles secundarias y accesos a parcelas. Un tramo de menos de unos 50 m entre dos intersecciones es demasiado corto para esto; allí los vehículos giran desde los carriles normales. Cuando otro mod construye los carriles de tráfico, las carreteras también aparecen, pero los vehículos usan el carril central como permite el juego: pueden seguir recto por él y seguir cruzándolo directamente hacia los accesos. Desactivado: las carreteras no aparecen en el menú; las ya construidas en una ciudad se mantienen y siguen funcionando." },
                { InfoviewName(InfoviewPrefabSystem.kParking), "Aparcamiento" },
                { InfoviewRowName(InfoviewPrefabSystem.kParkingRoads), "Aparcamiento en la calle" },
                { InfoviewRowHint(InfoviewPrefabSystem.kParkingRoads), "Nivel de ocupación de las plazas de aparcamiento a lo largo de cada carretera. Las carreteras sin aparcamiento se muestran en gris y aquellas donde lo has prohibido tienen su propio color." },
                { InfoviewRowName(InfoviewPrefabSystem.kParkingBuildings), "Edificios con aparcamiento" },
                { InfoviewRowHint(InfoviewPrefabSystem.kParkingBuildings), "Nivel de ocupación de los aparcamientos y garajes, así como de las plazas en los terrenos de otros edificios. Solo cuentan las plazas para coches, no las de los vehículos de servicio del propio edificio. Los edificios sin aparcamiento se muestran en gris." },
                { InfoviewRowName(InfoviewPrefabSystem.kParkingBanned), "Aparcamiento prohibido" },
                { InfoviewRowHint(InfoviewPrefabSystem.kParkingBanned), "Carreteras en las que has prohibido aparcar con la herramienta Restricciones de aparcamiento, en un lado o en ambos." },
                { InfoviewGradientEnd(InfoviewPrefabSystem.kParkingFree), "Libre" },
                { InfoviewGradientEnd(InfoviewPrefabSystem.kParkingFull), "Lleno" },
                { InfoviewName(InfoviewPrefabSystem.kTransit), "Acceso al transporte público" },
                { InfoviewRowName(InfoviewPrefabSystem.WalkRowName(0)), WalkRow(0) },
                { InfoviewRowHint(InfoviewPrefabSystem.WalkRowName(0)), kWalkHint },
                { InfoviewRowName(InfoviewPrefabSystem.WalkRowName(1)), WalkRow(1) },
                { InfoviewRowHint(InfoviewPrefabSystem.WalkRowName(1)), kWalkHint },
                { InfoviewRowName(InfoviewPrefabSystem.WalkRowName(2)), WalkRow(2) },
                { InfoviewRowHint(InfoviewPrefabSystem.WalkRowName(2)), kWalkHint },
                { InfoviewRowName(InfoviewPrefabSystem.WalkRowName(3)), WalkRow(3) },
                { InfoviewRowHint(InfoviewPrefabSystem.WalkRowName(3)), kWalkHint },
                { InfoviewRowName(InfoviewPrefabSystem.WalkRowName(4)), WalkRow(4) },
                { InfoviewRowHint(InfoviewPrefabSystem.WalkRowName(4)), kWalkHint + " Los edificios sin acceso a pie a ninguna parada también tienen este color." },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kTrafficLightsGroup), "Semáforos" },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SignalArrowsEnabled)), "Flechas en los semáforos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SignalArrowsEnabled)),
                    "Las luces de un semáforo muestran una flecha cuando todos los carriles a los que regulan van en el mismo sentido: izquierda, derecha, recto, recto o izquierda, recto o derecha, o cambio de sentido. La flecha sigue automáticamente a los carriles: cambia un conector o una flecha de carril, o asigna un semáforo propio a un giro en Semáforos manuales o temporizados, y cambiará con ellos. Una luz para carriles que van en distintos sentidos sigue siendo redonda. Funciona en los semáforos europeos y norteamericanos del propio juego —no en los de paquetes de recursos— y también cuando otro mod gestiona los semáforos. Desactivado: todas las luces son redondas, como en el juego base. Se aplica al instante." },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kSignsGroup), "Señales de tráfico" },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.GuideSignsEnabled)), "Señales antes de salidas de autopista" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.GuideSignsEnabled)),
                    "Coloca automáticamente carteles antes de cada salida de autopista. Los paneles indican hacia dónde lleva la salida, qué viene después por la autopista y una flecha por carril leída a partir de las conexiones de carriles: si cambias un conector o una flecha de carril, la señal se actualiza. Cuelgan de un pórtico en autopistas anchas y de un solo poste en las estrechas y ramales, y se colocan en el lateral en autopistas de doble sentido. Más adelante, otra señal indica la distancia hasta la salida cuando la autopista continúa lo suficiente sin otra salida. Una señal solo se coloca donde sus postes no invadan ninguna carretera: si la invaden, se desplaza a lo largo de la vía y se omite si no hay espacio libre. Para ocultar una señal o cambiar su texto, usa la página Señales de la herramienta Equipamiento vial. Se aplica al instante." },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ExitSignsEnabled)), "Señales en salidas de autopista" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ExitSignsEnabled)),
                    "Coloca la señal pequeña con flecha donde una salida se separa de la autopista. Una salida es un ramal: una autopista de sentido único que se desvía mientras continúa una más ancha. La señal se sitúa en el terreno libre entre ambas carreteras o junto a la autopista justo antes de la salida si no lo hay. Si no cabe en ningún sitio, no se coloca. Se aplica al instante." },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.StreetNameSignsEnabled)), "Nombres de calles en intersecciones" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.StreetNameSignsEnabled)),
                    "Coloca un poste con el nombre de las calles en cada intersección donde se crucen vías de distinto nombre, con una placa a lo largo de cada calle, y añade los nombres en los semáforos grandes del juego. En esas intersecciones se ocultan los carteles originales del juego, que muestran siempre el mismo nombre ficticio. Se aplica al instante." },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SignDensity)), "Cantidad de señales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SignDensity)),
                    "Pocas: una señal antes de cada salida de autopista y nombres de calles en una esquina de cada intersección. Normal: además una señal con la distancia a la salida y nombres de calles en dos esquinas opuestas. Muchas: hasta dos señales con la distancia y nombres de calles en cada esquina donde el juego tenga señal de calle o semáforo para ellas. Se aplica al instante." },
                { _setting.GetEnumValueLocaleID(TLMSetting.SignDensityEnum.Few), "Pocas" },
                { _setting.GetEnumValueLocaleID(TLMSetting.SignDensityEnum.Normal), "Normal" },
                { _setting.GetEnumValueLocaleID(TLMSetting.SignDensityEnum.Many), "Muchas" },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SignStyle)), "Estilo de las señales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SignStyle)),
                    "Según la ciudad: señales americanas en ciudades de temática norteamericana y europeas en cualquier otra. Americano: paneles verdes, número de salida en pestaña superior, distancias en millas y \"EXIT ONLY\" sobre amarillo cuando un carril termina en la salida. Europeo: paneles azules, flechas hacia arriba, distancias en metros y placas de calle azules. Se aplica al instante." },
                { _setting.GetEnumValueLocaleID(TLMSetting.SignStyleEnum.CityTheme), "Según la ciudad" },
                { _setting.GetEnumValueLocaleID(TLMSetting.SignStyleEnum.American), "Americano" },
                { _setting.GetEnumValueLocaleID(TLMSetting.SignStyleEnum.European), "Europeo" },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SignViewDistance)), "Distancia de visibilidad de las señales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SignViewDistance)),
                    "Las señales situadas más lejos de la cámara que este valor no se dibujan. Las que se verían diminutas en pantalla se omiten a cualquier distancia. Redúcela si el juego va lento con muchas señales a la vista. Se aplica al instante." },
                { TurnLaneRoadName(TurnLaneRoadSystem.kSmallRoad), "Carretera de dos carriles con carril de giro" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kSmallRoad), "Carretera de dos carriles, uno por sentido." + kTurnLaneRoad },
                { TurnLaneRoadName(TurnLaneRoadSystem.kSmallRoadParking), "Carretera de dos carriles con carril de giro y aparcamiento" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kSmallRoadParking), "Carretera de dos carriles, uno por sentido, con plazas de aparcamiento a ambos lados." + kTurnLaneRoad },
                { TurnLaneRoadName(TurnLaneRoadSystem.kSmallRoadAngledParking), "Carretera de dos carriles con carril de giro y aparcamiento en diagonal" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kSmallRoadAngledParking), "Carretera de dos carriles, uno por sentido, con plazas de aparcamiento en diagonal a ambos lados." + kTurnLaneRoad },
                { TurnLaneRoadName(TurnLaneRoadSystem.kMediumRoad), "Carretera de cuatro carriles con carril de giro" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kMediumRoad), "Carretera de cuatro carriles, dos por sentido." + kTurnLaneRoad },
                { TurnLaneRoadName(TurnLaneRoadSystem.kMediumRoadParking), "Carretera de cuatro carriles con carril de giro y aparcamiento" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kMediumRoadParking), "Carretera de cuatro carriles, dos por sentido, con plazas de aparcamiento a ambos lados." + kTurnLaneRoad },
                { TurnLaneRoadName(TurnLaneRoadSystem.kMediumRoadAngledParking), "Carretera de cuatro carriles con carril de giro y aparcamiento en diagonal" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kMediumRoadAngledParking), "Carretera de cuatro carriles, dos por sentido, con plazas de aparcamiento en diagonal a ambos lados." + kTurnLaneRoad },
                { TurnLaneRoadName(TurnLaneRoadSystem.kLargeRoad), "Carretera de seis carriles con carril de giro" },
                { TurnLaneRoadDescription(TurnLaneRoadSystem.kLargeRoad), "Carretera de seis carriles, tres por sentido." + kTurnLaneRoad },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kSegmentGroup), "Editor de marcas — división de segmentos" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kSegmentDevGroup), "División de segmentos — ajuste fino" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kInterfaceGroup), "Interfaz" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kMaintenanceGroup), "Mantenimiento" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kKeybindGroup), "Herramientas y atajos de teclado" },

                { _setting.GetOptionGroupLocaleID(TLMSetting.kOverlayGroup), "Superposiciones" },
                { _setting.GetOptionGroupLocaleID(TLMSetting.kOtherModsGroup), "Otros mods" },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.OtherModLanes)), "Cuando otro mod gestiona los carriles" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.OtherModLanes)),
                    "Solo un mod puede construir los carriles de tráfico del juego. Esto decide quién lo hace cuando otro mod, como Traffic, también quiere encargarse. Preguntarme: el otro mod los construye por ahora y un aviso te permite elegir. El otro mod los construye: Conectores de carriles, Flechas de carril, Señales de prioridad y Límites de velocidad se desactivan en Traffic, Lanes & Markings, así como todo lo demás que solo funciona mientras construye los carriles por sí mismo (como sus reglas de cambio de sentido, cambio de carril y giro en rojo, las isletas elevadas que cruzan carriles y los carriles centrales de giro), junto con cada configuración y política de ciudad que dependa de ello (Ajustes de ciudad muestra esas políticas bloqueadas); todas las demás marcas viales y el resto siguen funcionando. Traffic, Lanes & Markings los construye: se desactiva el constructor de carriles del otro mod, por lo que sus herramientas y las reglas creadas con él dejan de hacer efecto. Se aplica la próxima vez que inicies el juego. Sin un mod de este tipo, esta opción no cambia nada." },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLanesEnum.AskMe), "Preguntarme" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLanesEnum.OtherMod), "El otro mod los construye (TLM solo hace las marcas)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLanesEnum.TLM), "TLM los construye" },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.OtherModLights)), "Cuando otro mod gestiona los semáforos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.OtherModLights)),
                    "Decide quién controla los semáforos cuando otro mod —como Traffic Lights Enhancement, Traffic Tool Essentials, Traffic Manager o Traffic Light Manager— también lo hace. Preguntarme: ambos se ejecutan por ahora y un aviso te permite elegir. El otro mod los gestiona: los Semáforos manuales y temporizados se desactivan en Traffic, Lanes & Markings; lo que hayas configurado con ellos sigue guardado, y Alternar semáforos y el giro en rojo siguen funcionando. TLM los gestiona: los semáforos del otro mod y su herramienta de semáforos se desactivan. Las intersecciones configuradas en él vuelven a los semáforos normales del juego y Semáforos manuales y temporizados funcionan en ellas; lo que configuraste en el otro mod sigue guardado en la ciudad y vuelve a funcionar cuando le devuelves el control. Ejecutar ambos: ambos mods funcionan y no se te pregunta. Sin reinicio: el cambio se aplica al instante, también al devolver los semáforos al otro mod. Solo Preguntarme espera: hasta el próximo inicio del juego los semáforos se quedan como están. Cuando los semáforos cambian de manos, y cada vez que cargas una ciudad tras elegir, cada intersección con semáforos se reconfigura una vez, lo que puede tardar un momento en ciudades grandes. Sin un mod de este tipo, esta opción no cambia nada." },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLightsEnum.AskMe), "Preguntarme" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLightsEnum.OtherMod), "El otro mod los gestiona (herramientas de semáforos de TLM desactivadas)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLightsEnum.TLM), "TLM los gestiona" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModLightsEnum.Both), "Ejecutar ambos" },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.OtherModShapes)), "Cuando otro mod moldea las intersecciones" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.OtherModShapes)),
                    "Decide quién da forma a las intersecciones cuando Node Controller también está instalado. Preguntarme: ambos se ejecutan por ahora y un aviso te permite elegir. El otro mod las moldea: la herramienta Forma de intersección se desactiva en Traffic, Lanes & Markings; lo que hayas moldeado con ella se mantiene tal cual. TLM las moldea: se desactivan las partes de Node Controller que modifican carreteras, se reactiva el sistema de geometría vial propio del juego y la herramienta de Node Controller se cierra cada vez que se abre. Las intersecciones moldeadas con él conservan sus desplazamientos, corrimientos, rotaciones y pendientes porque están en las propias carreteras, pero Traffic, Lanes & Markings no tiene sus valores y no puede restablecerlos. Las esquinas arrastradas y las carreteras estiradas o retorcidas vuelven a la normalidad; siguen guardadas en la ciudad y reaparecen cuando Node Controller vuelve a encargarse. Dejar que lo haga TLM se aplica al instante, sin reiniciar. Devolver la tarea a Node Controller surte efecto desde el próximo inicio del juego. Sin Node Controller, esta opción no cambia nada." },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModShapesEnum.AskMe), "Preguntarme" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModShapesEnum.OtherMod), "El otro mod las moldea (herramienta Forma de intersección de TLM desactivada)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.OtherModShapesEnum.TLM), "TLM las moldea" },

                // Isletas elevadas. {ROAD}: nombre de la calle; {N}: número; {FROM}: uno de los carriles.
                { LocaleEN.IslandsId("Lane"), "{ROAD}, carril {N} desde la izquierda" },
                { LocaleEN.IslandsId("Bicycle"), "{ROAD}, carril bici {N} desde la izquierda" },
                { LocaleEN.IslandsId("Track"), "{ROAD}, vía {N} desde la izquierda" },
                { LocaleEN.IslandsId("Parking"), "{ROAD}, plazas de aparcamiento" },
                { LocaleEN.IslandsId("NoName"), "una carretera sin nombre" },
                { LocaleEN.IslandsId("Driveway"), "{ROAD}, acceso a una parcela" },
                { LocaleEN.IslandsId("Roundabout"), "la glorieta" },
                { LocaleEN.IslandsId("Junction"), "la intersección" },
                { LocaleEN.IslandsId("Side"), "un acceso a parcela" },
                { LocaleEN.IslandsId("Way"), "{FROM}, hacia {TO}" },
                { LocaleEN.IslandsId("More"), "{LIST}; y {N} más" },
                { LocaleEN.IslandsId("Confirm.Title"), "¿CERRAR EL ÚNICO PASO?" },
                { LocaleEN.IslandsId("Confirm.Text"), "Con esta isleta elevada, estos carriles dejan de tener salida:\n\n{LANES}\n\nLos vehículos que necesiten ir por ahí buscarán otro camino, y si no lo hay no podrán pasar. Los carriles se vuelven a abrir al eliminar la isleta." },
                { LocaleEN.IslandsId("Confirm.Yes"), "Construir la isleta" },
                { LocaleEN.IslandsId("Confirm.No"), "Dejarla fuera" },

                // Mensajes sobre otros mods. {NAME} y {MOD}: el mod implicado ({MOD} muestra
                // "el otro mod" cuando TLM no pudo identificar cuál); {BUILDER}: el mod que realiza
                // o realizaba la función; {PART}: uno de los textos Part; {LIST}: nombres de mods.
                { LocaleEN.OtherModsId("Title.Disabled"), "TLM FUE DESACTIVADO EXTERNAMENTE" },
                { LocaleEN.OtherModsId("Title.Patched"), "OTRO MOD MODIFICA CÓMO FUNCIONA TLM" },
                { LocaleEN.OtherModsId("Title.SameJob"), "OTRO MOD REALIZA LA MISMA FUNCIÓN QUE TLM" },
                { LocaleEN.OtherModsId("Part.Lanes"), "sistema de carriles" },
                { LocaleEN.OtherModsId("Part.Routes"), "sistema de rutas" },
                { LocaleEN.OtherModsId("Part.Markings"), "sistema de marcas viales" },
                { LocaleEN.OtherModsId("NoName"), "TLM no pudo determinar cuál es" },
                { LocaleEN.OtherModsId("OtherMod"), "el otro mod" },
                { LocaleEN.OtherModsId("Body.DisabledLikely"), "El {PART} de TLM se desactivó en segundo plano, y no por parte de TLM. Lo más probable es que haya sido {NAME}, otro mod instalado que hace la misma función; TLM no puede saberlo con certeza. TLM no está roto, fue desactivado desde fuera." },
                { LocaleEN.OtherModsId("Body.DisabledUnknown"), "Otro mod instalado desactivó el {PART} de TLM en segundo plano sin avisarte, y TLM no pudo identificar qué mod fue. TLM no está roto, fue desactivado desde fuera." },
                { LocaleEN.OtherModsId("Body.Lookalikes"), "Mods instalados con una parte similar al {PART} de TLM, lo cual no demuestra nada: {LIST}." },
                { LocaleEN.OtherModsId("Body.GameBack"), "Otro mod instalado volvió a activar el {PART} propio del juego junto al de TLM, y TLM no pudo identificar qué mod fue. Solo puede funcionar uno de los dos: ejecutar ambos a la vez puede cerrar el juego inesperadamente." },
                { LocaleEN.OtherModsId("Body.SecondBuilder"), "Otro mod instalado ({NAME}) ejecuta su propio {PART} junto al de TLM. Solo puede funcionar uno de los dos: ejecutar ambos a la vez puede cerrar el juego inesperadamente. TLM no está roto." },
                { LocaleEN.OtherModsId("Body.Patched"), "Otro mod instalado ({NAME}) ha modificado internamente el {PART} de TLM y puede impedir que funcione, sin avisarte. TLM no está roto." },
                { LocaleEN.OtherModsId("Body.Left"), "Otro mod instalado ({NAME}) realiza la misma función que el {PART} de TLM, y solo un mod puede encargarse de ello. TLM no está roto: dejó que se encargara {MOD} al iniciar el juego." },
                { LocaleEN.OtherModsId("Now.Mod"), "En esta sesión {BUILDER} realiza la función y el {PART} de TLM está desactivado." },
                { LocaleEN.OtherModsId("Now.Game"), "En esta sesión el {PART} propio del juego realiza la función y el de TLM está desactivado." },
                { LocaleEN.OtherModsId("Now.Tlm"), "TLM no ha encontrado ahora mismo ningún otro mod que realice esa función, así que el {PART} propio de TLM está activo y se encarga durante esta sesión." },
                { LocaleEN.OtherModsId("Done.SwitchedOn"), "Según lo que elegiste en las opciones, TLM volvió a activar su propio {PART}." },
                { LocaleEN.OtherModsId("Done.GameOff"), "TLM volvió a desactivar el propio del juego, de modo que el de TLM realiza la función." },
                { LocaleEN.OtherModsId("Done.StoodDown"), "Según lo que elegiste en las opciones, el {PART} propio de TLM realiza la función y la parte equivalente en {BUILDER} se desactivó para esta sesión." },
                { LocaleEN.OtherModsId("Done.Unpatched"), "TLM retiró ese cambio para esta sesión." },
                { LocaleEN.OtherModsId("Done.PatchLeft"), "TLM no pudo retirar ese cambio. Si las carreteras nuevas se crean sin carriles, elimina {MOD} y reinicia el juego." },
                { LocaleEN.OtherModsId("Lost.Tlm.Lanes"), "Si mantienes {MOD}, esto no funcionará en TLM:\nHerramientas: Conectores de carriles, Flechas de carril, Señales de prioridad y Límites de velocidad, junto con las velocidades predeterminadas por tipo de vía y las flechas pintadas de incorporación y cambio de sentido.\nEn intersecciones: reglas de cambio de sentido, cambio de carril y giro en rojo, el tipo de cambio de sentido de Forma de intersección y los semáforos peatonales en pasos a nivel con un programa de semáforos.\nEn carreteras: isletas elevadas que cruzan carriles y giros desde los carriles centrales de giro de TLM.\nEn Ajustar carreteras y el Constructor de glorietas: todo lo que requiera señales, flechas de carril, conectores de carriles o límites de velocidad.\nPolíticas: carriles exclusivos de giro, cambios de sentido, cambio de carril, giro en rojo, señales de prioridad en semáforos, carriles fijos donde las autopistas se bifurcan o confluyen, vehículos de emergencia que ignoran los conectores de carriles, y las de carreteras de alta prioridad y glorietas que dependen de las herramientas anteriores.\nSeguirán funcionando: todas las demás marcas viales, los semáforos (alternar, manuales y temporizados), las restricciones de aparcamiento y vehículos, los pasos de peatones, entrar en una intersección bloqueada y el resto de Ajustes de ciudad." },
                { LocaleEN.OtherModsId("Lost.Tlm.Routes"), "Si mantienes {MOD}, las Restricciones de vehículos (incluidas sus calles privadas), la política de carril bus y la política que permite a los vehículos de emergencia ignorar los conectores de carriles no funcionarán en TLM. Todo lo demás seguirá funcionando." },
                { LocaleEN.OtherModsId("Lost.Tlm.Markings"), "El editor de marcas viales está desactivado hasta que se reinicie el juego." },
                { LocaleEN.OtherModsId("Lost.IfTlm.Lanes"), "Si TLM toma el control, dejarán de funcionar las herramientas de carriles y las reglas creadas con {MOD}." },
                { LocaleEN.OtherModsId("Lost.IfTlm.Routes"), "Si TLM toma el control, dejarán de funcionar el sistema de rutas y sus efectos sobre los vehículos en {MOD}." },
                { LocaleEN.OtherModsId("Lost.Other"), "En esta sesión no funcionan las herramientas de carriles ni las reglas creadas con {BUILDER}." },
                { LocaleEN.OtherModsId("When.Tlm"), "REINICIO NECESARIO: si dejas que TLM tome el control, reinicia el juego. Hasta el reinicio no cambiará nada." },
                { LocaleEN.OtherModsId("When.Keep"), "TLM seguirá realizando la función hasta que cierres el juego. Mantener {MOD} surtirá efecto la próxima vez que lo inicies." },
                { LocaleEN.OtherModsId("Where"), "Puedes cambiar esta elección en Opciones → Traffic, Lanes & Markings → Otros mods; el cambio se aplicará a partir del siguiente inicio del juego." },
                { LocaleEN.OtherModsId("Button.Keep.Lanes"), "Mantener {MOD} (solo marcas en TLM)" },
                { LocaleEN.OtherModsId("Button.Keep.Routes"), "Mantener {MOD} (sin restricciones de vehículos en TLM)" },
                { LocaleEN.OtherModsId("Button.Tlm"), "Dejar que TLM tome el control" },
                { LocaleEN.OtherModsId("Button.Tlm.Restart"), "Dejar que TLM tome el control (requiere reinicio)" },
                { LocaleEN.OtherModsId("TownRoadLane.Title"), "Traffic, Lanes & Markings: Town Road Lane está instalado" },
                { LocaleEN.OtherModsId("TownRoadLane.Body"), "TLM realiza la función de Town Road Lane y ha desactivado su sistema de marcas viales para esta sesión. Las herramientas de Town Road Lane no funcionarán. TLM no importa las marcas que dibujaste con ese mod: vuelve a dibujarlas en TLM. Por favor, anula la suscripción a Town Road Lane." },
                { LocaleEN.OtherModsId("CarNavigation.Title"), "Traffic, Lanes & Markings: {MOD} dirige los vehículos" },
                { LocaleEN.OtherModsId("CarNavigation.Body"), "{MOD} usa su propia navegación para coches en lugar de la del juego. TLM la deja activa y ambos mods funcionan. Las restricciones de vehículos, los límites de velocidad y los conectores de carriles de TLM siguen funcionando junto a él. Las reglas de carril configuradas en {MOD} también deciden qué carril elige un vehículo, así que donde ambos mods tengan una regla para el mismo carril puede que los vehículos no hagan lo que configuraste en TLM. Configura cada carretera en uno solo de los dos mods." },
                { LocaleEN.OtherModsId("Lights.Title"), "OTRO MOD TAMBIÉN GESTIONA LOS SEMÁFOROS" },
                { LocaleEN.OtherModsId("Lights.When"), "SIN REINICIO: tu respuesta se aplica al instante. En una ciudad cargada, cada intersección con semáforos se reconfigurará una vez, lo que puede tardar un momento en ciudades grandes." },
                { LocaleEN.OtherModsId("Lights.Body"), "Otro mod instalado ({MOD}) gestiona sus propios semáforos, y TLM incluye Semáforos manuales y temporizados. Ambos pueden controlar los semáforos de la misma intersección. Hasta que elijas, ambos seguirán activos." },
                { LocaleEN.OtherModsId("Lights.IfMod"), "Si {MOD} los gestiona, los Semáforos manuales y temporizados se desactivan en TLM. Los semáforos que ya configuraste seguirán guardados, pero sin efecto. Alternar semáforos, el giro en rojo y el resto de TLM no se ven afectados por esta elección." },
                { LocaleEN.OtherModsId("Lights.IfBoth"), "Si ejecutas ambos, no se desactiva ninguna herramienta. Configura cada intersección en solo uno de los dos mods o sus semáforos podrían funcionar mal." },
                { LocaleEN.OtherModsId("Lights.IfTlm"), "Si TLM los gestiona, se desactivan los semáforos y su herramienta en {MOD}. Las intersecciones configuradas en ese mod vuelven a los semáforos normales del juego: esas configuraciones siguen guardadas en la ciudad, pero sin efecto hasta que le devuelvas el control. Los Semáforos manuales y temporizados de TLM funcionarán en esas intersecciones." },
                { LocaleEN.OtherModsId("Lights.Where"), "Puedes cambiar esta elección en cualquier momento en Opciones → Traffic, Lanes & Markings → Otros mods. El cambio allí también se aplica al instante, incluso al devolver los semáforos a {MOD}." },
                { LocaleEN.OtherModsId("Lights.Button.Keep"), "{MOD} los gestiona (herramientas de semáforos de TLM desactivadas)" },
                { LocaleEN.OtherModsId("Lights.Button.Tlm"), "Dejar que TLM los gestione" },
                { LocaleEN.OtherModsId("Lights.Button.Both"), "Ejecutar ambos" },
                { LocaleEN.OtherModsId("Lights.Failed.Title"), "TLM NO PUDO TOMAR EL CONTROL DE LOS SEMÁFOROS" },
                { LocaleEN.OtherModsId("Lights.Failed.Body"), "Elegiste que TLM gestione los semáforos, pero TLM no reconoce esta versión ({MOD}) y no pudo sustituirla. No se desactivó nada: ambos mods siguen activos. Configura cada intersección en uno solo de los dos o sus semáforos podrían funcionar mal. Puedes elegir otra opción en Opciones → Traffic, Lanes & Markings → Otros mods." },

                { LocaleEN.OtherModsId("Shapes.Title"), "OTRO MOD TAMBIÉN MOLDEA INTERSECCIONES" },
                { LocaleEN.OtherModsId("Shapes.When"), "SIN REINICIO si dejas que TLM lo haga: tu respuesta se aplica al instante. Las carreteras se reconstruirán una vez, lo que puede tardar un momento en ciudades grandes. REINICIO NECESARIO si más tarde quieres devolver la tarea a {MOD}." },
                { LocaleEN.OtherModsId("Shapes.Body"), "Otro mod instalado ({MOD}) moldea intersecciones, y TLM tiene la herramienta Forma de intersección. Ambos modifican las mismas carreteras. Hasta que elijas, ambos seguirán activos; no moldees la misma intersección con los dos." },
                { LocaleEN.OtherModsId("Shapes.IfMod"), "Si mantienes {MOD}, la herramienta Forma de intersección permanecerá desactivada en TLM mientras mantengas esa elección. Lo que hayas moldeado con ese mod seguirá igual. El resto de TLM no se ve afectado." },
                { LocaleEN.OtherModsId("Shapes.IfTlm"), "Si lo hace TLM, se desactivan las partes que modifican carreteras en {MOD}, se reactiva el sistema de geometría vial propio del juego y la herramienta en {MOD} se cierra cada vez que se abre. Sus desplazamientos, corrimientos, rotaciones y pendientes se mantienen porque están en las propias carreteras, pero TLM no tiene sus valores y no puede restablecerlos." },
                { LocaleEN.OtherModsId("Shapes.Lost"), "Lo que TLM no puede asumir: las esquinas arrastradas y las carreteras estiradas o retorcidas con {MOD} vuelven a la normalidad. Siguen guardadas en la ciudad y reaparecerán cuando {MOD} vuelva a encargarse." },
                { LocaleEN.OtherModsId("Shapes.Where"), "Puedes cambiar esta elección en Opciones → Traffic, Lanes & Markings → Otros mods. Dejar que lo haga TLM también surte efecto al instante allí; devolver la tarea a {MOD} se aplica a partir del próximo inicio del juego." },
                { LocaleEN.OtherModsId("Shapes.Button.Keep"), "Mantener {MOD} (herramienta Forma de intersección de TLM desactivada)" },
                { LocaleEN.OtherModsId("Shapes.Button.Tlm"), "Dejar que TLM lo haga" },
                { LocaleEN.OtherModsId("Shapes.Failed.Title"), "TLM NO PUDO ASUMIR LA FORMA DE LAS INTERSECCIONES" },
                { LocaleEN.OtherModsId("Shapes.Failed.Body"), "Elegiste que TLM moldee las intersecciones, pero TLM no reconoce esta versión ({MOD}) y no pudo sustituirla. No se desactivó nada: ambos mods siguen activos. No moldees la misma intersección con los dos. Puedes elegir otra opción en Opciones → Traffic, Lanes & Markings → Otros mods." },
                { LocaleEN.OtherModsId("Shapes.ToolOff.Title"), "Traffic, Lanes & Markings: la herramienta Forma de intersección está desactivada" },
                { LocaleEN.OtherModsId("Shapes.ToolOff.Body"), "Elegiste que {MOD} moldee las intersecciones, así que la herramienta Forma de intersección de TLM está desactivada. Para usarla, elige \"TLM las moldea\" en Opciones → Traffic, Lanes & Markings → Otros mods. No hace falta reiniciar." },

                // Confirmaciones de las herramientas de ciudad.
                { LocaleEN.CityToolsId("RemoveTypes.Title"), "¿ELIMINAR EL TRÁFICO MARCADO?" },
                { LocaleEN.CityToolsId("RemoveTypes.Text"), "Todos los vehículos de los tipos marcados desaparecerán ahora, junto con su carga; también los peatones, si están marcados. Los ciudadanos no se pierden: continúan con su día. El tráfico vuelve por sí solo. Esta acción no se puede deshacer." },
                { LocaleEN.CityToolsId("RemoveTypes.Yes"), "Eliminarlos" },
                { LocaleEN.CityToolsId("ResetStuck.Title"), "¿RESTABLECER VEHÍCULOS ATASCADOS?" },
                { LocaleEN.CityToolsId("ResetStuck.Text"), "Un vehículo de cada grupo circular que se bloquea mutuamente recibe una nueva ruta, y también cada vehículo que el propio juego considera atascado —lo que puede ser un gran número en un atasco largo—. Aquellos que sigan sin moverse después son eliminados junto con su carga. Esto tarda alrededor de medio minuto con el juego en marcha." },
                { LocaleEN.CityToolsId("ResetStuck.Yes"), "Restablecerlos" },
                { LocaleEN.CityToolsId("ReplaceFile.Title"), "¿REEMPLAZAR EL ARCHIVO?" },
                { LocaleEN.CityToolsId("ReplaceFile.Text"), "Ya existe un archivo con este nombre:\n\n{FILE}\n\nAl exportar se reemplazará todo su contenido. Esta acción no se puede deshacer." },
                { LocaleEN.CityToolsId("ReplaceFile.Yes"), "Reemplazarlo" },
                { LocaleEN.CityToolsId("No"), "Cancelar" },

                // Aviso tras un cambio en una carretera que hizo que TLM descartara ajustes.
                // {LIST}: los textos siguientes, uno por tipo; {COUNT}: cuántos de ese tipo.
                { LocaleEN.DroppedId("Title"), "Carretera modificada" },
                { LocaleEN.DroppedId("Text"), "Ajustes de TLM eliminados: {LIST}" },
                // {NAMES}: carriles y carreteras en las intersecciones.
                { LocaleEN.DroppedId("Islands"), "Isletas elevadas: {LIST}" },
                { LocaleEN.DroppedId("ClosedWay.One"), "{COUNT} paso por una intersección está ahora cerrado ({NAMES})" },
                { LocaleEN.DroppedId("ClosedWay.More"), "{COUNT} pasos por intersecciones están ahora cerrados ({NAMES})" },
                { LocaleEN.DroppedId("OpenWay.One"), "{COUNT} carril se quedaría sin salida, así que los vehículos siguen pasando sobre la isleta allí ({NAMES}); elimina la isleta y vuelve a dibujarla para cerrarlo" },
                { LocaleEN.DroppedId("OpenWay.More"), "{COUNT} carriles se quedarían sin salida, así que los vehículos siguen pasando sobre las isletas allí ({NAMES}); elimina las isletas y vuelve a dibujarlas para cerrarlas" },
                { LocaleEN.DroppedId("LaneConnector.One"), "{COUNT} conector de carriles" },
                { LocaleEN.DroppedId("LaneConnector.More"), "{COUNT} conectores de carriles" },
                { LocaleEN.DroppedId("LaneArrow.One"), "flechas de carril de {COUNT} carril" },
                { LocaleEN.DroppedId("LaneArrow.More"), "flechas de carril de {COUNT} carriles" },
                { LocaleEN.DroppedId("PrioritySign.One"), "{COUNT} señal de prioridad" },
                { LocaleEN.DroppedId("PrioritySign.More"), "{COUNT} señales de prioridad" },
                { LocaleEN.DroppedId("JunctionRule.One"), "restricciones de intersección de {COUNT} carretera" },
                { LocaleEN.DroppedId("JunctionRule.More"), "restricciones de intersección de {COUNT} carreteras" },
                { LocaleEN.DroppedId("TrafficLightProgram.One"), "{COUNT} programa de semáforos" },
                { LocaleEN.DroppedId("TrafficLightProgram.More"), "{COUNT} programas de semáforos" },
                { LocaleEN.DroppedId("TrafficLightRoad.One"), "{COUNT} carretera en un programa de semáforos" },
                { LocaleEN.DroppedId("TrafficLightRoad.More"), "{COUNT} carreteras en programas de semáforos" },
                { LocaleEN.DroppedId("LaneSpeedLimit.One"), "{COUNT} límite de velocidad de carril" },
                { LocaleEN.DroppedId("LaneSpeedLimit.More"), "{COUNT} límites de velocidad de carril" },
                { LocaleEN.DroppedId("VehicleRestriction.One"), "{COUNT} restricción de vehículos" },
                { LocaleEN.DroppedId("VehicleRestriction.More"), "{COUNT} restricciones de vehículos" },
                { LocaleEN.DroppedId("RoadLine.One"), "{COUNT} línea vial modificada" },
                { LocaleEN.DroppedId("RoadLine.More"), "{COUNT} líneas viales modificadas" },
                { LocaleEN.DroppedId("RoadDrawing.One"), "{COUNT} línea, relleno o símbolo dibujado" },
                { LocaleEN.DroppedId("RoadDrawing.More"), "{COUNT} líneas, rellenos o símbolos dibujados" },
                { LocaleEN.DroppedId("SpeedLimit.One"), "{COUNT} límite de velocidad" },
                { LocaleEN.DroppedId("SpeedLimit.More"), "{COUNT} límites de velocidad" },
                { LocaleEN.DroppedId("ParkingBan.One"), "prohibición de aparcamiento en {COUNT} lado de carretera" },
                { LocaleEN.DroppedId("ParkingBan.More"), "prohibiciones de aparcamiento en {COUNT} lados de carretera" },
                { LocaleEN.DroppedId("RoadEndShape.One"), "forma de intersección de {COUNT} extremo de carretera" },
                { LocaleEN.DroppedId("RoadEndShape.More"), "forma de intersección de {COUNT} extremos de carretera" },
                { LocaleEN.DroppedId("JunctionType.One"), "tipo de nodo de {COUNT} intersección" },
                { LocaleEN.DroppedId("JunctionType.More"), "tipo de nodo de {COUNT} intersecciones" },
                { LocaleEN.DroppedId("TrafficLightChoice.One"), "ajuste de semáforos de {COUNT} intersección" },
                { LocaleEN.DroppedId("TrafficLightChoice.More"), "ajustes de semáforos de {COUNT} intersecciones" },
                { LocaleEN.DroppedId("MarkingMode.One"), "ajuste de marcas manuales de {COUNT} intersección" },
                { LocaleEN.DroppedId("MarkingMode.More"), "ajustes de marcas manuales de {COUNT} intersecciones" },
                { LocaleEN.DroppedId("RoadDressing.One"), "farolas de {COUNT} carretera" },
                { LocaleEN.DroppedId("RoadDressing.More"), "farolas de {COUNT} carreteras" },
                { LocaleEN.DroppedId("BridgePillar.One"), "cambio en {COUNT} pilar de puente" },
                { LocaleEN.DroppedId("BridgePillar.More"), "cambios en {COUNT} pilares de puente" },
                { LocaleEN.DroppedId("RoadEdging.One"), "guardarraíl o valla en {COUNT} lado de carretera" },
                { LocaleEN.DroppedId("RoadEdging.More"), "guardarraíles o vallas en {COUNT} lados de carretera" },
                { LocaleEN.DroppedId("OverheadWires.One"), "cables aéreos ocultos de {COUNT} carretera" },
                { LocaleEN.DroppedId("OverheadWires.More"), "cables aéreos ocultos de {COUNT} carreteras" },
                { LocaleEN.DroppedId("PrivateStreet.One"), "calle privada en {COUNT} carretera" },
                { LocaleEN.DroppedId("PrivateStreet.More"), "calles privadas en {COUNT} carreteras" },
                { LocaleEN.DroppedId("TrainSignal.One"), "{COUNT} señal ferroviaria retenida" },
                { LocaleEN.DroppedId("TrainSignal.More"), "{COUNT} señales ferroviarias retenidas" },
                { LocaleEN.DroppedId("RoadSign.One"), "cambio en {COUNT} señal de tráfico" },
                { LocaleEN.DroppedId("RoadSign.More"), "cambios en {COUNT} señales de tráfico" },
                { LocaleEN.DroppedId("PinnedRoute.One"), "{COUNT} ruta fijada" },
                { LocaleEN.DroppedId("PinnedRoute.More"), "{COUNT} rutas fijadas" },
                { LocaleEN.DroppedId("PinnedRoutePart.One"), "parte de {COUNT} ruta fijada (ahora más corta o fragmentada)" },
                { LocaleEN.DroppedId("PinnedRoutePart.More"), "partes de {COUNT} rutas fijadas (ahora más cortas o fragmentadas)" },
                { LocaleEN.DroppedId("CrosswalkStyle.One"), "estilo de paso de peatones de {COUNT} carretera" },
                { LocaleEN.DroppedId("CrosswalkStyle.More"), "estilos de paso de peatones de {COUNT} carreteras" },
                { LocaleEN.DroppedId("MovedDot.One"), "{COUNT} punto de marca desplazado" },
                { LocaleEN.DroppedId("MovedDot.More"), "{COUNT} puntos de marca desplazados" },
                // Frase aparte después de la lista.
                { LocaleEN.DroppedId("TrafficLightGreen.One"), "{COUNT} carretera entra ahora en una intersección con programa de semáforos y aún no tiene luz verde asignada: su tráfico esperará en rojo hasta que la configures" },
                { LocaleEN.DroppedId("TrafficLightGreen.More"), "{COUNT} carreteras entran ahora en intersecciones con programa de semáforos y aún no tienen luz verde asignada: su tráfico esperará en rojo hasta que las configures" },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentJunctionRestrictions)), "Restricciones de intersección" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentJunctionRestrictions)),
                    "Mantiene visibles en el mapa los iconos de restricciones de intersección siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. Solo se muestra lo que hayas modificado (pasos de peatones, cambios de sentido, cambios de carril, giro en rojo) y no se puede hacer clic en los iconos hasta activar la herramienta de Restricciones de intersección." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentLaneConnectors)), "Conectores de carriles" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentLaneConnectors)),
                    "Mantiene dibujadas en el mapa las conexiones de carriles que hayas creado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. No pueden editarse hasta activar la herramienta de Conectores de carriles." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateLaneConnectorTool)), "Activar herramienta de conectores de carriles" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateLaneConnectorTool)),
                    "Activa o desactiva la herramienta de Conectores de carriles. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleLaneConnectorToolBinding)), "Alternar conectores de carriles (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleLaneConnectorToolBinding)),
                    "Activa o desactiva la herramienta de Conectores de carriles: selecciona una intersección, haz clic en un carril o vía de entrada y después en los de salida hacia los que puede dirigirse. Funciona en carreteras y en vías de tranvía, tren y metro. Por defecto: Ctrl+Shift+C. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.StayInLaneBinding)), "Mantener el carril (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.StayInLaneBinding)),
                    "En la herramienta de Conectores de carriles, con una intersección seleccionada: conecta cada carril y cada vía con el que sigue recto, impidiendo cambiar de carril dentro de la intersección. Pulsa de nuevo para alternar: ambos sentidos, un sentido, el otro, sin conectores. Para intersecciones de hasta cuatro carreteras. Por defecto: Ctrl+S. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentPrioritySigns)), "Señales de prioridad" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentPrioritySigns)),
                    "Mantiene en el mapa las señales de prioridad, ceda el paso y stop que hayas colocado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. No se puede hacer clic en los iconos hasta activar la herramienta de Señales de prioridad." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivatePrioritySignTool)), "Activar herramienta de señales de prioridad" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivatePrioritySignTool)),
                    "Activa o desactiva la herramienta de Señales de prioridad. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.TogglePrioritySignToolBinding)), "Alternar señales de prioridad (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.TogglePrioritySignToolBinding)),
                    "Activa o desactiva la herramienta de Señales de prioridad: selecciona una intersección y haz clic en el icono de cada carretera entrante para alternar entre sin señal, prioridad, ceda el paso y stop. Por defecto: Ctrl+Shift+P. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateLaneArrowTool)), "Activar herramienta de flechas de carril" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateLaneArrowTool)),
                    "Activa o desactiva la herramienta de Flechas de carril. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleLaneArrowToolBinding)), "Alternar flechas de carril (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleLaneArrowToolBinding)),
                    "Activa o desactiva la herramienta de Flechas de carril: selecciona una intersección y haz clic en los botones de izquierda, recto y derecha de cada carril de entrada. Por defecto: Ctrl+Shift+A. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.DedicatedTurningLanesBinding)), "Carriles exclusivos de giro (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.DedicatedTurningLanesBinding)),
                    "En la herramienta de Flechas de carril, con una intersección seleccionada: asigna a cada acceso carriles separados para girar y para seguir recto. Pulsa de nuevo para pasar al siguiente esquema; tras el último, la intersección vuelve a las flechas del juego. Alt+clic en el botón de un carril hace lo mismo para un solo acceso. Por defecto: Ctrl+D. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateJunctionRestrictionTool)), "Activar herramienta de restricciones de intersección" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateJunctionRestrictionTool)),
                    "Activa o desactiva la herramienta de Restricciones de intersección. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleJunctionRestrictionToolBinding)), "Alternar restricciones de intersección (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleJunctionRestrictionToolBinding)),
                    "Activa o desactiva la herramienta de Restricciones de intersección: selecciona una intersección y haz clic en los iconos de sus accesos para alternar pasos de peatones, cambios de sentido, cambios de carril y giro en rojo. Por defecto: Ctrl+Shift+J. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ResetSelectionBinding)), "Restablecer selección (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ResetSelectionBinding)),
                    "Mientras una herramienta de TLM tiene una intersección seleccionada, la devuelve a la configuración original del juego: Restricciones de intersección restablece sus pasos de peatones, Conectores de carriles elimina sus conectores, Flechas de carril elimina sus flechas y Señales de prioridad quita sus señales. En Límites de velocidad selecciona \"velocidad propia de la carretera\". Por defecto: Supr (Delete). Solo actúa mientras alguna de esas herramientas está activa." },
                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentSpeedLimits)), "Límites de velocidad" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentSpeedLimits)),
                    "Mantiene en el mapa los límites de velocidad que hayas fijado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. No se puede hacer clic en los iconos hasta activar la herramienta de Límites de velocidad." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateSpeedLimitTool)), "Activar herramienta de límites de velocidad" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateSpeedLimitTool)),
                    "Activa o desactiva la herramienta de Límites de velocidad. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleSpeedLimitToolBinding)), "Alternar límites de velocidad (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleSpeedLimitToolBinding)),
                    "Activa o desactiva la herramienta de Límites de velocidad: elige una velocidad en su ventana y haz clic en una carretera o vía para establecer su límite. Por defecto: Ctrl+Shift+L. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SpeedLimitUpBinding)), "Límites de velocidad: siguiente velocidad superior (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SpeedLimitUpBinding)),
                    "En la herramienta de Límites de velocidad: selecciona la siguiente velocidad más alta. Por defecto: =. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SpeedLimitDownBinding)), "Límites de velocidad: siguiente velocidad inferior (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SpeedLimitDownBinding)),
                    "En la herramienta de Límites de velocidad: selecciona la siguiente velocidad más baja. Por defecto: -. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SpeedLimitUnlimitedBinding)), "Límites de velocidad: sin límite (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SpeedLimitUnlimitedBinding)),
                    "En la herramienta de Límites de velocidad: selecciona \"sin límite\", para que los vehículos circulen a su velocidad máxima. Por defecto: /. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SpeedUnitMph)), "Velocidades en mph" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SpeedUnitMph)),
                    "La herramienta de Límites de velocidad muestra y selecciona velocidades en millas por hora en lugar de kilómetros por hora. Solo afecta a la visualización; los límites establecidos no cambian. El mismo selector está en la ventana de la herramienta." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentParkingRestrictions)), "Restricciones de aparcamiento" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentParkingRestrictions)),
                    "Mantiene en el mapa las prohibiciones de aparcamiento junto al bordillo que hayas fijado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. No se puede hacer clic en los iconos hasta activar la herramienta de Restricciones de aparcamiento." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateParkingRestrictionTool)), "Activar herramienta de restricciones de aparcamiento" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateParkingRestrictionTool)),
                    "Activa o desactiva la herramienta de Restricciones de aparcamiento. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleParkingRestrictionToolBinding)), "Alternar restricciones de aparcamiento (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleParkingRestrictionToolBinding)),
                    "Activa o desactiva la herramienta de Restricciones de aparcamiento: haz clic en un lado de una carretera, o en su icono, para prohibir o volver a permitir el aparcamiento allí. Por defecto: Ctrl+Shift+K. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentVehicleRestrictions)), "Restricciones de vehículos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentVehicleRestrictions)),
                    "Mantiene un marcador en cada carretera con restricciones de vehículos y en cada calle privada siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. Abre la herramienta de Restricciones de vehículos para verlas y modificarlas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateVehicleRestrictionTool)), "Activar herramienta de restricciones de vehículos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateVehicleRestrictionTool)),
                    "Activa o desactiva la herramienta de Restricciones de vehículos. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleVehicleRestrictionToolBinding)), "Alternar restricciones de vehículos (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleVehicleRestrictionToolBinding)),
                    "Activa o desactiva la herramienta de Restricciones de vehículos: apunta a una carretera y haz clic en un icono de vehículo para prohibir o volver a permitir ese tipo de vehículo —bicicletas incluidas— en los carriles de ese sentido; los coches y camiones también pueden desincentivarse, y el icono de la casa evita el tráfico de paso por la calle. Por defecto: Ctrl+Shift+V. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentTrafficLightPrograms)), "Semáforos temporizados" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentTrafficLightPrograms)),
                    "Mantiene un marcador en cada intersección con un programa temporizado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateManualTrafficLightTool)), "Activar herramienta de semáforos manuales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateManualTrafficLightTool)),
                    "Activa o desactiva la herramienta de Semáforos manuales. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleManualTrafficLightToolBinding)), "Alternar semáforos manuales (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleManualTrafficLightToolBinding)),
                    "Activa o desactiva la herramienta de Semáforos manuales: haz clic en una intersección con semáforos y luego en sus señales para cambiarlas entre rojo y verde. Por defecto: Ctrl+Shift+N. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateTimedTrafficLightTool)), "Activar herramienta de semáforos temporizados" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateTimedTrafficLightTool)),
                    "Activa o desactiva la herramienta de Semáforos temporizados. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleTimedTrafficLightToolBinding)), "Alternar semáforos temporizados (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleTimedTrafficLightToolBinding)),
                    "Activa o desactiva la herramienta de Semáforos temporizados: haz clic en una intersección con semáforos y crea un programa de fases en la ventana que se abre. Por defecto: Ctrl+Shift+G. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateAdjustRoadsTool)), "Activar herramienta de ajustar carreteras" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateAdjustRoadsTool)),
                    "Activa o desactiva la herramienta de Ajustar carreteras. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleAdjustRoadsToolBinding)), "Alternar ajustar carreteras (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleAdjustRoadsToolBinding)),
                    "Activa o desactiva la herramienta de Ajustar carreteras: elige un tramo de carreteras y luego aplica o elimina conjuntos de reglas a lo largo de él (vía prioritaria, carretera de alta prioridad, glorieta) desde su ventana. Por defecto: Ctrl+Shift+R. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateEditNetworkTool)), "Activar herramienta de editar red" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateEditNetworkTool)),
                    "Activa o desactiva la herramienta de Editar red. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleEditNetworkToolBinding)), "Alternar editar red (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleEditNetworkToolBinding)),
                    "Activa o desactiva la herramienta de Editar red: apunta a una carretera y haz clic para añadir un nodo y dividirla en dos, cambia a Eliminar nodo para unir dos carreteras en una, o a Conectar para construir un tramo curvo o en bucle entre dos extremos. Paralela construye una segunda carretera junto a un tramo, e Intersecar crea una intersección donde dos carreteras se cruzan sin ella. Pendiente uniforme, Línea y Círculo alinean los nodos de carreteras ya existentes. Unir nodos convierte dos intersecciones en una, Dividir nodo mueve parte de las carreteras de una intersección a un nodo nuevo, e Invertir da la vuelta a una carretera. Desbloquear convierte en ordinaria una carretera que pertenece a un edificio, o permite que las herramientas de TLM la modifiquen cuando debe seguir vinculada a él. Por defecto: Ctrl+Shift+E. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateJunctionShapeTool)), "Activar herramienta de forma de intersección" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateJunctionShapeTool)),
                    "Activa o desactiva la herramienta de Forma de intersección. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleJunctionShapeToolBinding)), "Alternar forma de intersección (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleJunctionShapeToolBinding)),
                    "Activa o desactiva la herramienta de Forma de intersección: selecciona una intersección, elige su tipo de nodo en la ventana, ajusta cuánto se retrae cada carretera, su desplazamiento lateral, rotación, pendiente, anchura e inclinación, aplana o inclina la intersección o alinea sus carreteras. Por defecto: Ctrl+Shift+H. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateRoadDressingTool)), "Activar herramienta de equipamiento vial" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateRoadDressingTool)),
                    "Activa o desactiva la herramienta de Equipamiento vial. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleRoadDressingToolBinding)), "Alternar equipamiento vial (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleRoadDressingToolBinding)),
                    "Activa o desactiva la herramienta de Equipamiento vial: elige farolas, guardarraíles y vallas, o cables aéreos ocultos en la ventana y luego haz clic en una carretera, un tramo o toda una calle para aplicarlos. Para los pilares de puente, haz clic en uno para moverlo, cambiar su modelo o eliminarlo. Por defecto: Ctrl+Shift+D. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateTrainSignalTool)), "Activar herramienta de señales ferroviarias" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateTrainSignalTool)),
                    "Activa o desactiva la herramienta de Señales ferroviarias. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleTrainSignalToolBinding)), "Alternar señales ferroviarias (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleTrainSignalToolBinding)),
                    "Activa o desactiva la herramienta de Señales ferroviarias: haz clic en una bifurcación de tren o metro y luego en una señal para detener allí los trenes de esa vía o dejarlos pasar de nuevo. Las señales muestran si la vía está libre incluso sin la herramienta activa. Por defecto: Ctrl+Shift+I. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateRoundaboutTool)), "Activar constructor de glorietas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateRoundaboutTool)),
                    "Activa o desactiva el Constructor de glorietas. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleRoundaboutToolBinding)), "Alternar constructor de glorietas (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleRoundaboutToolBinding)),
                    "Activa o desactiva el Constructor de glorietas: mantén pulsado sobre una intersección y arrastra hacia fuera para definir el radio; suelta para convertirla en una glorieta terminada con sus carreteras conectadas, señales de ceda el paso, conectores de carriles, sin pasos de peatones ni aparcamiento en la anilla y con un borde interior pintado. En la ventana se elige la carretera que forma la anilla. Por defecto: Ctrl+Shift+O. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.OverlayOpacity)), "Opacidad de las superposiciones" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.OverlayOpacity)),
                    "Nivel de opacidad de los iconos que las herramientas dibujan sobre el mapa, como los iconos de semáforos en las intersecciones. Valores más bajos dejan ver mejor la ciudad. Se aplica al instante." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.IconSize)), "Tamaño de los iconos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.IconSize)),
                    "Tamaño de los iconos que las herramientas dibujan sobre el mapa. Los iconos más grandes son más fáciles de pulsar; los más pequeños tapan menos la carretera." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.WindowTransparency)), "Transparencia de las ventanas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.WindowTransparency)),
                    "Grado de transparencia de la caja de herramientas y de las ventanas de este mod cuando el puntero no está encima. Al pasar el puntero por encima son siempre opacas. Con 0% permanecen siempre opacas. Se aplica al instante." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.InterfaceScale)), "Escala de la interfaz" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.InterfaceScale)),
                    "Tamaño de la caja de herramientas, de las ventanas de este mod y de su texto, aplicado sobre la escala propia del juego. Las ventanas que ya no quepan donde las colocaste se mueven de nuevo dentro de la pantalla. Los iconos del mapa tienen su propio ajuste de tamaño arriba. Se aplica al instante." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToolGuidesEnabled)), "Guías de herramientas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToolGuidesEnabled)),
                    "Muestra una guía breve junto a la caja de herramientas la primera vez que abres cada herramienta: qué hace y qué pulsar primero. Cada guía aparece una sola vez. Desactívalo para no ver ninguna." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ShowToolGuidesAgain)), "Volver a mostrar las guías de herramientas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ShowToolGuidesAgain)),
                    "Cada herramienta volverá a mostrar su guía una vez más la próxima vez que la abras." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentMarkings)), "Marcas viales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentMarkings)),
                    "Mantiene un anillo verde en cada intersección y bordillos verdes en cada carretera donde hayas dibujado o cambiado marcas, siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentTrafficLights)), "Semáforos añadidos o eliminados" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentTrafficLights)),
                    "Mantiene un icono en cada intersección donde hayas añadido o quitado semáforos manualmente, siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. No se puede hacer clic en ellos hasta activar la herramienta Alternar semáforos." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentManualTrafficLights)), "Semáforos manuales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentManualTrafficLights)),
                    "Mantiene un marcador en cada intersección bajo control manual siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentTrainSignals)), "Señales ferroviarias" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentTrainSignals)),
                    "Mantiene un icono en cada señal ferroviaria que hayas puesto en alto siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentLaneArrows)), "Flechas de carril" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentLaneArrows)),
                    "Mantiene dibujadas en sus carriles las flechas que hayas fijado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. No se pueden editar hasta activar la herramienta Flechas de carril." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentPinnedRoutes)), "Ajustar carreteras: rutas fijadas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentPinnedRoutes)),
                    "Mantiene dibujadas en el mapa las rutas que fijaste en la ventana de Ajustar carreteras siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentEditNetwork)), "Editar red: carreteras de edificio desbloqueadas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentEditNetwork)),
                    "Mantiene un anillo en las carreteras de cualquier edificio que hayas abierto a las herramientas con Desbloquear siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa. Las demás carreteras que edites son ordinarias y no tienen anillo." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentJunctionShapes)), "Forma de intersección" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentJunctionShapes)),
                    "Mantiene un anillo en cada intersección cuyo tipo de nodo o extremos de carretera hayas modificado siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PersistentRoadDressing)), "Equipamiento vial" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PersistentRoadDressing)),
                    "Mantiene un anillo en cada carretera, pilar de puente y señal que hayas modificado con Equipamiento vial siempre que la caja de herramientas de TLM esté abierta, independientemente de la herramienta activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.RemoveAllTrafficLights)), "Eliminar todos los semáforos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.RemoveAllTrafficLights)),
                    "Desactiva los semáforos en todas las intersecciones de la ciudad cargada. Los pasos a nivel conservan sus señales porque el juego las exige, y las intersecciones con programa manual o temporizado conservan sus semáforos y el programa, salvo que Semáforos temporizados esté desactivado en esta ciudad. Las nuevas intersecciones en carreteras grandes seguirán teniendo semáforos al construirse, salvo que se desactive la política de la ciudad \"Añadir semáforos automáticamente\" (Ajustes de ciudad, Políticas); usa la herramienta Alternar semáforos para modificar intersecciones concretas. Solo disponible con una ciudad cargada." },
                { _setting.GetOptionWarningLocaleID(nameof(TLMSetting.RemoveAllTrafficLights)),
                    "¿Eliminar los semáforos de todas las intersecciones de esta ciudad? Las intersecciones con programa manual o temporizado los conservarán, salvo que Semáforos temporizados esté desactivado: entonces se eliminarán tanto los semáforos como el programa. Esta acción no se puede deshacer, salvo volviéndolos a añadir intersección por intersección." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateTrafficLightTool)), "Activar herramienta de semáforos" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateTrafficLightTool)),
                    "Activa o desactiva la herramienta de Alternar semáforos. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleTrafficLightToolBinding)), "Alternar herramienta de semáforos (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleTrafficLightToolBinding)),
                    "Activa o desactiva la herramienta de Alternar semáforos: haz clic en una intersección para añadir o quitar sus semáforos. Por defecto: Ctrl+Shift+T. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba o la caja de herramientas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.EdgeLineEnabled)), "Línea de borde en carreteras urbanas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.EdgeLineEnabled)),
                    "Añade la línea de borde junto al bordillo en las carreteras urbanas normales (carriles de coche de 3 m), igual que en las autopistas." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.EdgeLineStyle)), "Estilo de línea de borde" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.EdgeLineStyle)),
                    "Estilo de malla usado solo para la línea de borde automática junto al bordillo; las líneas dibujadas con la herramienta de marcas conservan su propio estilo." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.YellowLeftLineEnabled)), "Línea de borde izquierda amarilla (EE. UU.)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.YellowLeftLineEnabled)),
                    "En ciudades con temática norteamericana, las carreteras de sentido único y las divididas añaden una línea amarilla en el borde izquierdo (junto a la mediana) de la calzada, al estilo estadounidense; la línea blanca permanece junto al bordillo. No afecta a las ciudades con temática europea." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ParkingMarkingsEnabled)), "Marcar zonas de aparcamiento en línea" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ParkingMarkingsEnabled)),
                    "Dibuja una línea a lo largo de las zonas de aparcamiento en línea con un trazo transversal en cada extremo del bloque. Las carreteras sin subcarril Parking Lane 2 (sentido único de 3 carriles, variantes asimétricas) quedan sin marcar — misma cobertura que en la v1.1." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ParkingLineStyle)), "Estilo de línea de aparcamiento" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ParkingLineStyle)),
                    "La línea longitudinal dibujada a lo largo de la zona de aparcamiento." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ParkingEndStyle)), "Estilo de trazo final de aparcamiento" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ParkingEndStyle)),
                    "El corto trazo perpendicular al principio y al final de un bloque de aparcamiento. \"Ninguna\" desactiva los trazos." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SegmentMinLengthM)), "Longitud mínima de segmento (m)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SegmentMinLengthM)),
                    "Cuando las líneas dibujadas se cruzan, se dividen en segmentos (cada uno puede ocultarse o cambiar de estilo). Los segmentos más cortos que este valor se fusionan con el vecino. Menor = segmentos más finos en marcas muy densas; mayor = menos fragmentos diminutos por líneas que solo se rozan. Por defecto: 1,0 m." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SegmentAnchorDeadZoneM)), "Zona muerta alrededor de puntos de anclaje (m)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SegmentAnchorDeadZoneM)),
                    "Los cruces más cercanos a este valor respecto al extremo de una línea no la dividen. Las líneas que salen del mismo punto de anclaje se solapan durante el primer metro o dos; sin esta zona muerta, ese solapamiento genera microsegmentos fantasma. Menor = permite divisiones más cerca de los puntos; mayor = comportamiento más estable junto a los anclajes. Por defecto: 2,0 m." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SegmentMinCrossingAngleDeg)), "Ángulo mínimo de cruce (°)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SegmentMinCrossingAngleDeg)),
                    "Dos líneas que se encuentran con un ángulo menor que este valor cuentan como roce, no como cruce — sin división. Con 0° cada contacto divide, y las líneas casi paralelas pueden producir grupos de microsegmentos. Por defecto: 8°." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.SegmentHitClusterM)), "Radio de agrupación de cruces (m)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.SegmentHitClusterM)),
                    "Un cruce muy oblicuo se detecta como varios puntos de intersección casi idénticos; los puntos dentro de este radio se unifican en una sola división. Menor = sobreviven más de esos casi duplicados como divisiones separadas. Por defecto: 1,5 m." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleToolboxBinding)), "Caja de herramientas" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleToolboxBinding)),
                    "Abre y cierra la caja de herramientas, igual que el botón de la fila superior izquierda." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ActivateMarkingTool)), "Activar herramienta de marcas viales" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ActivateMarkingTool)),
                    "Activa o desactiva la herramienta de personalización de marcas viales por nodo. Igual que el atajo de teclado de abajo, pero funciona siempre (un botón no puede ser interceptado por otros mods)." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleMarkingToolBinding)), "Alternar herramienta de marcas viales (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleMarkingToolBinding)),
                    "Activa o desactiva la herramienta de personalización de marcas viales por nodo. Por defecto: Ctrl+M. Si el atajo no funciona (otro mod lo intercepta), usa el botón de arriba." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.CycleMarkingStyleBinding)), "Cambiar estilo de marca vial (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.CycleMarkingStyleBinding)),
                    "Mientras la herramienta de marcas viales está activa, alterna entre Continua → Discontinua → … El estilo elegido se usa para la SIGUIENTE línea que dibujes. Por defecto: Y. El color de los puntos de extremo refleja el estilo actual." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.EnterAreaModeBinding)), "Iniciar polígono de área (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.EnterAreaModeBinding)),
                    "Con un nodo seleccionado, inicia el modo de polígono de área: haz clic en los puntos de anclaje para crear una zona rellena. Pulsa la misma tecla de nuevo o Esc para cancelar. Por defecto: A." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.CycleAreaStyleBinding)), "Cambiar estilo de área (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.CycleAreaStyleBinding)),
                    "Mientras la herramienta de marcas viales está activa, cada pulsación cambia la SIGUIENTE área que cierres a otro estilo de relleno. Recorre todos los estilos y vuelve a empezar; las isletas elevadas y tus plantillas se eligen en el panel. Por defecto: U." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.ToggleUndergroundViewBinding)), "Vista subterránea (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.ToggleUndergroundViewBinding)),
                    "Mientras cualquier herramienta de TLM está abierta, alterna entre la superficie y la vista subterránea: el terreno se vuelve translúcido y la herramienta trabaja sobre túneles, líneas de metro y las intersecciones subterráneas. Al cerrar la herramienta vuelve a la superficie. Por defecto: Av Pág (Page Down), la tecla con la que el juego baja al subsuelo. Solo actúa mientras hay una herramienta de TLM abierta." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.EnterSymbolModeBinding)), "Colocar símbolos (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.EnterSymbolModeBinding)),
                    "En la herramienta de marcas viales, con una intersección o carretera seleccionada: empieza a colocar símbolos y textos en sus carriles, como un número de velocidad, BUS, una bicicleta, una flecha o un texto propio. Pulsa la misma tecla de nuevo o Esc para salir. Por defecto: T. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.CopyMarkingsBinding)), "Copiar marcas viales (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.CopyMarkingsBinding)),
                    "En la herramienta de marcas viales, con una intersección seleccionada: copia sus líneas, rellenos y símbolos dibujados a mano, sus puntos desplazados, su interruptor de \"marcas viales originales\" y el estilo de paso de peatones de cada carretera. Con una carretera seleccionada: copia sus líneas, rellenos y símbolos dibujados a mano, sus puntos desplazados, cómo se dibuja cada línea del juego y su interruptor de \"marcas viales originales\". La copia se conserva hasta cerrar el juego; no se guarda con la ciudad. Por defecto: Ctrl+C. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetOptionLabelLocaleID(nameof(TLMSetting.PasteMarkingsBinding)), "Pegar marcas viales (atajo)" },
                { _setting.GetOptionDescLocaleID(nameof(TLMSetting.PasteMarkingsBinding)),
                    "En la herramienta de marcas viales, con una intersección seleccionada: reemplaza sus marcas dibujadas a mano por las copiadas, carretera por carretera en sentido horario y punto por punto a través de cada carretera, y establece su interruptor de \"marcas viales originales\" y el estilo de paso de peatones de cada carretera según lo copiado. Con una carretera seleccionada: reemplaza sus marcas dibujadas a mano por las copiadas de una carretera, punto por punto a lo ancho y fila por fila a lo largo, y ajusta cómo se dibujan las líneas del juego y su interruptor de \"marcas viales originales\". No se puede pegar la copia de una intersección en una carretera ni la de una carretera en una intersección. Cualquier línea o relleno sin punto coincidente se omite. Si la intersección o carretera ya tiene marcas, pide una segunda pulsación. Por defecto: Ctrl+V. Solo actúa mientras esta herramienta está activa." },

                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.WhiteSolid), "Blanca continua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.WhiteSolidThick), "Blanca continua (gruesa)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.WhiteDashed), "Blanca discontinua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.YellowSolid), "Amarilla continua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.WhiteSolid_G87), "Blanca continua (10 cm)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.WhiteDashed_G87), "Blanca discontinua (10 cm)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.EdgeLineStyleEnum.YellowSolid_G87), "Amarilla continua (10 cm)" },

                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.WhiteDashedDense), "Blanca discontinua (densa)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.WhiteDashed), "Blanca discontinua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.WhiteSolid), "Blanca continua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.YellowDashed), "Amarilla discontinua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.YellowSolid), "Amarilla continua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.WhiteSolid_G87), "Blanca continua (10 cm)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.WhiteDashed_G87), "Blanca discontinua (10 cm)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.YellowSolid_G87), "Amarilla continua (10 cm)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.YellowDashed_G87), "Amarilla discontinua (10 cm)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.BlueSolid_G87), "Azul continua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingLineStyleEnum.BlueDashed_G87), "Azul discontinua" },

                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingEndStyleEnum.None), "Ninguna" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingEndStyleEnum.WhiteSolid), "Blanca continua" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingEndStyleEnum.WhiteSolidThick), "Blanca continua (gruesa)" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingEndStyleEnum.WhiteTerminal_G87), "Línea terminal blanca" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingEndStyleEnum.YellowTerminal_G87), "Línea terminal amarilla" },
                { _setting.GetEnumValueLocaleID(TLMSetting.ParkingEndStyleEnum.BlueSolid_G87), "Azul continua" },
            };
        }

        public void Unload() { }
    }
}

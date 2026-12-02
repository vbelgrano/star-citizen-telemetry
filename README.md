# SC Telemetry

Panel de telemetría en tiempo real para **Star Citizen**, para el PC o para una tablet al lado del teclado.
*Real-time telemetry dashboard for Star Citizen, on your PC or on a tablet next to your keyboard. — [English below](#english)*

> Proyecto de fans no oficial, no afiliado con el grupo de empresas Cloud Imperium.
> Star Citizen® es una marca registrada de Cloud Imperium Rights LLC.

**⬇ Descargas / Downloads:** [última versión (Windows, Android y Linux)](../../releases/latest)

---

## Capturas
*Interfaz en inglés (también en español).*

![Pestaña Vuelo](docs/img/flight.png)

| | |
|---|---|
| **Nave**<br>![Pestaña Nave](docs/img/ship.png) | **Piloto**<br>![Pestaña Piloto](docs/img/pilot.png) |
| **Navegación**<br>![Pestaña Navegación](docs/img/navigation.png) | **Sesión**<br>![Pestaña Sesión](docs/img/session.png) |
| **Historial**<br>![Pestaña Historial](docs/img/history.png) | **Ajustes**<br>![Pestaña Ajustes](docs/img/settings.png) |

## Qué muestra
- **Vuelo:** brújula, velocidad, altitud y altura sobre el suelo, fuerza G, tren, VTOL y luces, testigos de cabina,
  combustible con consumo y autonomía estimada, boost y control de vuelo.
- **Nave:** potencia por sistema, armas y contramedidas, testigos en detalle, ajustes de HUD y vibración del stick.
- **Piloto:** salud, oxígeno, saciedad, hidratación, temperatura, pulso, entorno, CrimeStat y lesiones.
- **Navegación:** ubicación y zonas (armisticio, jurisdicción), viaje cuántico, misiones, grupo y tripulación,
  refinería y hangar.
- **Sesión e historial:** gráficas de los últimos 5 minutos, distancia, máximos, economía (balance por hora),
  combate, registro de actividad y el resumen de todas tus sesiones.
- **Avisos** en ámbar y rojo con umbrales configurables y **sonidos suaves** (altura baja, combustible, misil…).
- **Modo tablet:** el PC reenvía los datos a una tablet Android de tu red wifi.
- **Overlay para streamers (opcional):** una página local para la fuente *Navegador* de OBS, con fondo transparente
  (velocidad, combustible, testigos…). Ver [docs/OVERLAY.md](docs/OVERLAY.md).
- Español e inglés.

## ¿Es seguro?
- Solo **lee** datos. No modifica archivos del juego, no inyecta nada en su proceso y no envía tus datos del juego a ningún servidor.
- Usa la **API local de telemetría** que trae el propio juego (`127.0.0.1:2942`, solo accesible desde tu PC) y el
  archivo `Game.log` que escribe el juego.
- El modo tablet abre el puerto **47621** solo en tu red local y pide un **PIN de 6 cifras** que se genera al instalar
  (Ajustes → Tablets). El PIN no viaja por la red y tras 5 intentos fallidos se bloquea un minuto. Las tablets reciben
  datos de solo lectura. Si no usas tablet, desactívalo en Ajustes y el puerto queda cerrado.
- El overlay para OBS viene **desactivado**. Si lo activas, abre el puerto **47622** solo en `127.0.0.1` (nada sale
  del PC) y no incluye datos personales (ni nombre, ni saldo, ni grupo).
- El código es abierto: puedes revisarlo y compilarlo tú mismo.

## Requisitos
- Windows 10/11 de 64 bits y Star Citizen 4.10 o posterior (LIVE).
- Tablet opcional: Android 7.1 o posterior, en la misma wifi que el PC.

## Instalación (PC)
1. **Activa la API del juego** (una sola vez). Abre PowerShell y ejecuta:
   ```powershell
   setx GRPC_CLIENT_SERVER_ENABLED true
   ```
   Cierra **del todo** el RSI Launcher (también desde la bandeja del sistema) y vuelve a abrirlo.
2. Descarga `SCTelemetry-Windows.zip` de la página de *Releases*, descomprímelo donde quieras y ejecuta
   `SC Telemetry.exe`.
   - Windows SmartScreen puede avisar porque el programa no está firmado: *Más información → Ejecutar de todas formas*.
   - Si usas la tablet, permite el acceso en **redes privadas** cuando lo pregunte el firewall.
3. Entra en el juego y siéntate a los mandos. Arriba a la izquierda, el icono de **emisión** (gRPC) se pone en
   **verde** cuando llegan datos en directo (al pasar el ratón pone *gRPC · EN DIRECTO*).

## Instalación (tablet Android)
1. Descarga `SCTelemetry.apk` en la tablet y ábrelo. Android pedirá permiso para instalar apps desde ese origen.
2. Con el programa abierto en el PC, abre la app en la tablet: tu PC aparece solo en la lista. Si no, escribe la IP
   del PC (la ves con `ipconfig`).
3. Escribe el **PIN** que ves en el PC en *Ajustes → Tablets* (o al pasar el ratón por el icono de la tablet, arriba a la izquierda).

## Ajustes
En la pestaña **Ajustes**: umbrales de aviso, sonido, metros o pies, m/s o km/h, idioma, tamaño de la interfaz,
tablets (PIN) y **carpeta del juego** (si lo tienes en otro disco; vacío = se detecta sola). Se guardan en
`%USERPROFILE%\AppData\LocalLow\SC Telemetry\SC Telemetry\settings.json`.

## Linux (experimental)
Star Citizen funciona en Linux con Wine/Proton (normalmente Lutris). La versión de Linux de SC Telemetry:
1. Activa la API en el entorno del juego: en Lutris, *Configurar → Opciones del sistema → Variables de entorno*,
   añade `GRPC_CLIENT_SERVER_ENABLED` = `true`.
2. Busca el juego sola en los prefijos habituales (`~/Games/star-citizen`, `~/.wine`…). Si no lo encuentra, pon en
   *Ajustes → Carpeta del juego* la carpeta `…/drive_c/Program Files/Roberts Space Industries/StarCitizen` de tu prefijo.
3. Aún no se ha probado con jugadores de Linux: si la usas, cuéntanos en un *issue* si funciona.

## Limitaciones conocidas
- El juego no ofrece: contactos de radar, carga de la bodega, calidad del mineral al minar, chat ni el bloqueo de
  puertas o de componentes. La carga se muestra solo como estimación (comprado − vendido en terminales).
- Los vehículos de tierra no envían telemetría de vuelo en 4.10.
- En la 5.0 (PTU) CIG tiene la telemetría desactivada por ahora; el programa ya está preparado para cuando vuelva.
- Los datos entre el PC y la tablet van sin cifrar por tu red local (protegidos por el PIN, no por cifrado).

## Preguntas frecuentes
**¿Me pueden sancionar por usarlo?**
Usa la API de telemetría que el propio juego incluye y que se activa con una variable oficial
(`GRPC_CLIENT_SERVER_ENABLED`), y solo lee datos. No toca la memoria ni los archivos del juego. Aun así, es un proyecto
no oficial: no puedo garantizar nada en nombre de CIG.

**El icono de gRPC (emisión, arriba a la izquierda) está en ámbar: "esperando al juego".**
La API no está activa. Repite el paso 1 de la instalación y asegúrate de cerrar del todo el RSI Launcher (también el
icono de la bandeja) antes de volver a abrirlo. Solo funciona dentro del juego, no en el menú del launcher.

**No veo datos de vuelo.**
Solo llegan sentado a los mandos de una nave espacial. A pie se ven los datos del personaje.

**La tablet no encuentra el PC.**
Comprueba que están en la misma wifi y que el firewall de Windows permite el programa en redes privadas. Si sigue sin
aparecer, escribe la IP del PC a mano.

**¿Funciona en la 5.0?**
Está preparado, pero CIG tiene la telemetría desactivada por ahora en el PTU de la 5.0.

## Informar de un fallo
Abre un [issue](../../issues) explicando qué hacías y qué esperabas ver. Si adjuntas registros:
- El del programa está en `%USERPROFILE%\AppData\LocalLow\SC Telemetry\SC Telemetry\Player.log`.
- **No subas tu `Game.log` completo a un sitio público:** contiene tu nick, tu id de jugador y datos de tu sesión.
  Copia solo las líneas que hagan falta y sustituye tu nick y tus números de id.

## Para desarrolladores
Unity 6 (6000.3.24f1, URP, UI Toolkit). Arquitectura, fuentes de datos y modo tablet:
[docs/ARQUITECTURA.md](docs/ARQUITECTURA.md), [docs/GRPC_API.md](docs/GRPC_API.md),
[docs/MODO_TABLET.md](docs/MODO_TABLET.md) y [TELEMETRY.md](TELEMETRY.md).
Tests sin Unity: `dotnet test Tools/Tests.DotNet`.

Licencia [MIT](LICENSE). Componentes de terceros: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

---

## English

**SC Telemetry** shows live flight, ship, character, navigation and session data from Star Citizen, with colour-coded
warnings, gentle audio alerts, a session history and an optional Android tablet companion.

**Is it safe?** It is read-only. It uses the game's own local telemetry API (`127.0.0.1:2942`) and the game's
`Game.log`. It does not modify game files, inject into the game or send your game data to any server. Tablet mode only
listens on your local network (port 47621) and requires a 6-digit PIN (Settings → Tablets) that never travels over
the network; it can be switched off entirely. The optional OBS overlay is off by default; when enabled it only
listens on `127.0.0.1` (port 47622) and contains no personal data. The source code is open.

**Install (PC):**
1. Enable the game's API once: run `setx GRPC_CLIENT_SERVER_ENABLED true` in PowerShell, then fully quit and reopen
   the RSI Launcher.
2. Download `SCTelemetry-Windows.zip` from *Releases*, unzip it and run `SC Telemetry.exe` (SmartScreen: *More info →
   Run anyway*; allow private networks in the firewall if you use a tablet).
3. Join the game and sit at the controls; the broadcast icon (gRPC) at the top left turns **green** when live data arrives.

**Download:** [latest release](../../releases/latest).

**Tablet:** install `SCTelemetry.apk` (Android 7.1+), open it with the PC app running on the same Wi-Fi and pick your
PC from the list (or type its IP) and enter the PIN shown in the PC app.

**Language:** Settings → Language (Español / English).

**Known limitations:** the game does not expose radar contacts, cargo hold contents, mining scan data or chat. Ground
vehicles send no flight telemetry in 4.10. Telemetry is currently disabled by CIG in the 5.0 PTU.

**Bug reports:** open an [issue](../../issues). Do not upload your full `Game.log` publicly: it contains your
nickname, player id and session details. Paste only the relevant lines and redact them.

Unofficial fan project, not affiliated with the Cloud Imperium group of companies. Star Citizen® is a registered
trademark of Cloud Imperium Rights LLC. Licensed under [MIT](LICENSE).

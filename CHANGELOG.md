# Cambios

## Sin publicar (0.2.1)
- **Pestaña Mandos (primera entrega):** botones que pulsan tus teclas del juego (las por defecto más las que hayas
  cambiado en Opciones → Controles), con el estado real de cada sistema: energía, motores, escudos, armas, luces,
  tren, VTOL, desacoplado, G-safe, puertas... Barra fija y página Vuelo; los peligrosos (eyectar, autodestrucción)
  se mantienen pulsados un segundo. Desde la tablet funcionan si lo permites en el PC. Solo Windows.
- **Cronómetros:** cuenta atrás con nombre (cuantanio, refinería...), atajos de 15 y 20 min; siguen contando con
  la app cerrada y avisan con un sonido al terminar.
- **Mandos, segunda vuelta:** subpaneles en mosaico con aspecto de consola ámbar; panel de escudos con la nave
  vista desde arriba (toca un lado para reforzarlo, el centro para igualar); desacoplado se marca en rojo;
  «Cambiar teclas» para elegir desde la app qué tecla envía cada botón; arreglado «Star Citizen no está abierto»
  con el juego abierto.
- **Mandos, tercera vuelta:** el juego tiene un momento para recuperar el teclado tras pasar al frente antes de
  recibir la tecla; Sistemas arriba a la derecha y cronómetros en una franja baja desplazable. Las pestañas de
  arriba se desplazan en horizontal si no caben.
- **Mandos, cuarta vuelta:** dos columnas (mandos a la izquierda; sistemas, escudos y cronómetros a la derecha);
  en el panel de escudos, el holograma de la nave en la que vas visto desde arriba y en ámbar; bip al pulsar
  (se puede quitar en Ajustes → Sonido). Arreglado el envío de teclas desde Unity (no encontraba el juego).
- **Mandos, subpáginas:** VUELO, COMBATE (armas, defensa, objetivos, torreta), A PIE (equipo y emotes, que se
  envían por el chat del juego y no necesitan tecla) y HERRAMIENTAS (minería, salvamento, pantallas, avisos,
  TrackIR). Cronómetros en una línea y la última pulsación en pequeño.
- **Emotes por chat arreglados:** el comando se teclea con las teclas reales de tu distribución de teclado (el juego
  ignoraba el texto inyectado y el chat se quedaba vacío). Arreglada también la compilación para Android.
- **Balance del historial más fiel:** las compras de naves y equipo de nave van aparte y ya no cuentan como pérdida; el
  dato calculado con el log pasa a llamarse "Balance en el log".
- **Saldo real:** el historial guarda el saldo que da la API del juego en las sesiones jugadas con la app abierta
  (incluye los pagos de misiones, que el log casi nunca recoge). El historial se recalcula una vez.
- **Lesiones corregidas:** tumbarte en una cama médica ya no borra las lesiones de Piloto; solo desaparecen las que la
  cama llega a operar.
- Radar: cuando te fijan suena una sirena de peligro (antes un pip suave) y se repite mientras dure.
- Misil: alarma propia de pitidos rápidos y agudos, cada 2 s mientras dure, sea cual sea el nivel del testigo.

## 0.2.0 — 2 de diciembre de 2026
- **Balance corregido:** las ventas de mercancía rechazadas por el servidor ya no cuentan como ingreso (se llegaban a
  sumar más de 100 millones). El historial recalcula todas las sesiones al abrirse.
- Nuevo dato **Premios de misión** (aviso "Awarded N aUEC") en Sesión, separado del comercio.
- **Overlay para streamers:** página local para la fuente Navegador de OBS (velocidad, combustible, testigos...).
  Desactivado por defecto; solo escucha en `127.0.0.1`.
- Imágenes de naves en PNG de 512 px (los GIF no se cargaban).
- Una nave sin imagen ni holograma muestra un recuadro que lo indica.
- Historial: las sesiones aparecen según se analizan y la caché se guarda a trozos.
- Nuevas señales del log: muerte al destruirse la nave, ruta cuántica con obstrucción, cola de entrada al juego,
  cirugía en cama médica (solo borra las lesiones operadas) y tamaño de la flota.
- Paleta para daltonismo en Ajustes.
- **Mientras no mirabas:** al volver a la app (o a la tablet) tras más de 45 s fuera, un aviso resume lo importante que
  pasó: muertes, contratos, lesiones nuevas... Se cierra solo a los 90 s.
- **Estadísticas por nave** en Historial: horas y aUEC por hora de las tres naves más usadas (una sesión con varias
  naves reparte tiempo y balance a partes iguales).
- **Cuaderno de a bordo:** toca una sesión del Historial y se resume en líneas legibles (duración, naves, lugares,
  misiones, comercio, premios, balance, muertes); botón Copiar.
- **Rentabilidad** en Historial: aUEC por hora de comercio, de premios de misión y balance, sobre el tiempo en el
  universo persistente, y tu mejor sesión. El historial se recalcula una vez (caché v4).
- **Autonomía por nave:** cada ficha puede definir sus minutos de aviso y crítico de hidrógeno (en el inspector de
  Unity); con 0 se usan los de Ajustes. Ver [docs/NAVES.md](docs/NAVES.md).
- Para desarrollo: test de cobertura de traducciones y GitHub Actions con los tests .NET.

## 0.1.0 — primera versión pública
- Fichas de naves, con imagen 2D u holograma 3D en Vuelo y Nave, y ajuste para elegir 2D o 3D.
- Hologramas con superficies sombreadas: se reconoce mejor la forma de la nave.
- Desacoplado vuelve a verse en Vuelo.
- Balance por hora con la variación real del saldo (incluye misiones).
- Textos que faltaban en inglés.
- Datos de las fichas: rol, tamaño, tripulación y carga.
- Sin aviso de hidrógeno a 0 % con los motores apagados.
- VTOL atenuado con los motores apagados (el juego no actualiza el dato).
- Dashboard en siete pestañas: Vuelo, Nave, Piloto, Navegación, Sesión, Historial y Ajustes.
- Fuente principal: API local de telemetría del juego (gRPC). Complemento: `Game.log`.
- Avisos con umbrales configurables y sonidos suaves.
- Lesiones, misiones (también abandonadas), grupo y tripulación, refinería y hangar.
- Historial de todas las sesiones guardadas por el juego.
- Modo tablet: el PC reenvía los datos a una tablet Android de la red local.
- Español e inglés; metros o pies; m/s o km/h.
- Carpeta del juego configurable, con detección automática (otras unidades en Windows; Wine/Lutris en Linux).
- Versión de Linux experimental.

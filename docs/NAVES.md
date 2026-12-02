# Fichas e imágenes de naves

Al subirte a una nave, **Vuelo** la muestra en *Estado de la nave* y **Nave** en *Potencia*, con los datos de su ficha
en la tarjeta *Nave*. Sin ficha ni imagen,
la app se ve como siempre. Las siluetas solo ocupan el hueco libre de cada tarjeta.

## Fichas
Una por nave en `Assets/Resources/Ships` (*Create → SC Telemetry → Ficha de nave* para añadir otra):

| Campo | Para qué |
|---|---|
| `classNames` | Clases del juego o su principio (`RSI_Galaxy`). Gana la coincidencia más larga; la clase se ve en **Nave**. |
| `imageName` | Nombre del fichero de imagen, sin extensión. |
| `role`, `size`, `crew`, `cargoScu`, `notes` | Datos opcionales; vacío o 0 no se muestra. La telemetría del juego no los da. |

## 2D o 3D, y builds
En **Ajustes** de la app, *Naves en 2D* elige imagen en lugar de holograma (cada dispositivo el suyo).

Para ver las naves en tu build de PC o en la tablet, marca en Unity el menú **SC Telemetry → Incluir naves en las builds
(solo uso personal)** antes de compilar. Esas builds **no se pueden publicar**: llevan al lado
`NO_PUBLICAR_lleva_naves.txt` y `package_release.py` se niega a empaquetarlas. Desmárcalo para las versiones públicas.

## Hologramas 3D
En el editor de Unity se leen de `Assets/Art/Ships/holo` si existe; las builds los leen siempre de la
carpeta `ships/holo` de datos de la app.

En Unity, la ficha tiene la sección **Holograma 3D**: elige de la lista, busca el fichero o **arrástralo** desde el
Explorador (se copia a la carpeta de la app).

Si la ficha tiene `holoName` y existe `ships/holo/<holoName>.holo` (junto a las imágenes), se ve la nave en 3D girando
en vez de la imagen. El formato es SCH2 v2.

Los `.holo` están en el repositorio (`Assets/Art/Ships/`), pero las builds **no los incluyen** salvo que se marque el
menú de uso personal. Derivan de modelos del juego, propiedad de CIG.

## Editar un `.holo` en Blender
Instala `Tools/Ships/holo_blender.py` en *Edit → Preferences → Add-ons → Install from Disk* y actívalo. Después:
*File → Import → SC holograma (.holo)*, edita y *File → Export → SC holograma (.holo)*.

- **Conservar** (por defecto): salen las líneas originales y las aristas que marques con *Edge → Mark Sharp*.
- **Recalcular**: salen los bordes y las aristas de 30 grados o más (úsalo si has rehecho la malla).
- Se exportan los objetos seleccionados (o todos los visibles). La proa mira hacia +Y.

Un holograma editado sigue siendo derivado del original: las mismas condiciones para publicarlo.

## Imágenes
En Unity, abre la ficha y **arrastra la imagen** a *Arrastra aquí la imagen*: se copia (a 512 px) a la carpeta de la app y
se apunta en `imageName`. La ficha no guarda la imagen.

Están en el repositorio (`Assets/Art/Ships/`), pero las builds no las incluyen salvo que se marque el menú de uso
personal. En ejecución, la app las lee (PNG o JPG) de la carpeta `ships` de sus datos.

- **Windows:** `%USERPROFILE%\AppData\LocalLow\Kiwogames.com\SC Telemetry\ships`
- **Android:** `Android/data/<id de la app>/files/ships` (copia por USB; la carpeta se crea al subir a una nave)
- **Linux:** `~/.config/unity3d/Kiwogames.com/SC Telemetry/ships`

Para convertir una carpeta de GIF/PNG/JPG a PNG de 512 px y copiarla en Windows:

```powershell
powershell -ExecutionPolicy Bypass -File Tools\Ships\import_images.ps1 -Source "C:\ruta\a\imagenes"
```

## Convertir modelos GLB a `.holo`
Con Blender (descomprime Draco y simplifica la malla):

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Tools\Ships\glb2holo.py -- "C:\carpeta\glb" "C:\carpeta\salida"
```

Ver los permisos necesarios para publicar en [ESTADO.md](ESTADO.md).

## Autonomía propia de cada nave
En el inspector de una ficha (`Assets/Resources/Ships`), sección "Avisos propios de esta nave", `fuelMinutesWarn` y
`fuelMinutesCrit` fijan los minutos de hidrógeno por debajo de los cuales avisa esa nave. Con 0 usa los de Ajustes
(Autonomía). Ninguna ficha trae valores todavía: se rellenan según tu experiencia con cada nave.

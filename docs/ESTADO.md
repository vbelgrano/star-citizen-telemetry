# Estado del proyecto (30 de noviembre de 2026)

Nota interna de trabajo.

## Publicado
- **0.1.0** en GitHub (Release con Windows, Android y Linux experimental), más las capturas del README.

## En local, sin publicar (rama `feature/ship-data`)
- Fichas de naves (`Assets/Resources/Ships`, 268; 265 con holograma) e imagen o nave en 3D en **Vuelo** y **Nave**.
- Ajuste 2D / 3D, arrastrar imagen o `.holo` a la ficha, opción de incluir las naves en builds personales
  (ver [NAVES.md](NAVES.md)).
- Correcciones: desacoplado visible; hidrógeno a 0 con motores apagados ya no avisa; VTOL atenuado con motores
  apagados.

- Balance por hora calculado con la variación real del saldo, desde que la app ve el primero.

## Copias de seguridad
- Copia local en `Documentos\SC Telemetry backup` (historial git en `repo.bundle` y los ficheros de naves).
  Se recupera con `git clone repo.bundle carpeta`.

## Pendiente
- Subir a git cuando el autor dé el OK (versión sin donaciones, con las naves).
- Probar la build de PC y de tablet con naves (tamaño del APK y fluidez del 3D sin comprobar).
- Tres naves sin holo (Anvil F7A, Anvil F8C, Kruger P-52): muestran "Sin imagen ni holograma para esta nave".

## Permisos necesarios para publicar las naves
El autor declara tener permiso para publicar las imágenes y los hologramas de `Assets/Art/Ships/`. Las naves siguen
siendo propiedad de CIG. Las builds públicas no incluyen las naves salvo que se marque el menú de uso personal.

- Decisión del autor: publicar en el repositorio las imágenes y hologramas de `Assets/Art/Ships/`, bajo su
  responsabilidad.
- Esto no es asesoramiento legal.

## Observado en la API (4.10)
- Desacoplado llega como `ifcs_coupled.enabled = false`.
- Con los motores apagados `hydrogen_fuel` llega a 0 aunque la planta esté encendida.
- Con los motores apagados el estado del VTOL no se actualiza.
- En salto cuántico el testigo THR queda en rojo (en cabina se ve GAS): es del juego. La velocidad llega a 0.
- Los vehículos terrestres no envían `vehicle`; la app solo sabe cuál es por `Game.log`.
- No hay alcance de radar ni contactos.

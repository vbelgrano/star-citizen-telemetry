# Publicar una versión

Repositorio: https://github.com/vbelgrano/star-citizen-telemetry · ramas `main` (versiones) y `develop` (trabajo),
con ramas `feature/…` y `fix/…` que salen de `develop`. Los commits se firman con el email anónimo de GitHub
configurado en este repositorio (`git config user.email`): no uses otro.

## 1. Preparar
- Sube la versión en Unity (*Project Settings → Player → Version*) y añade la sección en `CHANGELOG.md`.
- Pasa los tests: `dotnet test Tools/Tests.DotNet`.

## 2. Builds (desde `develop`)
En *Build Profiles*: **Windows** → `Builds/Windows/SC Telemetry X.Y.Z`, **Android** → `Builds/Android/SC Telemetry X.Y.Z`,
**Linux** → `Builds/Linux`.

## 3. Empaquetar
```powershell
python Tools/Publish/package_release.py X.Y.Z
```
Crea en `Builds/Release` los ficheros con los nombres que enlaza el README (`SCTelemetry-Windows.zip`,
`SCTelemetry.apk`, `SCTelemetry-Linux.tar.gz`), sin las carpetas `…_DoNotShip`, con permisos de ejecución en Linux,
y avisa si encuentra datos personales dentro (rutas de usuario, emails, ids).

## 4. Versión en git
```powershell
git checkout main
git merge --no-ff develop -m "Release X.Y.Z"
git tag vX.Y.Z
git checkout develop
git merge --ff-only main
git push origin main develop --tags
```

## 5. GitHub Release
```powershell
gh release create vX.Y.Z --title "SC Telemetry X.Y.Z" --notes-file notas.md Builds/Release/SCTelemetry-Windows.zip Builds/Release/SCTelemetry.apk Builds/Release/SCTelemetry-Linux.tar.gz
```
Los enlaces `releases/latest/download/…` del README apuntan siempre a la última versión.

## 6. itch.io (opcional)
Proyecto de tipo *Tool* con los mismos ficheros (Windows, Android y Linux), la descripción del README. Gratis, sin pagos ni donaciones. Enlaza al repositorio de GitHub.

## 7. Normas de CIG
Mantén el aviso de proyecto no oficial (README, licencia y Ajustes → Acerca de) y no uses logos ni arte de CIG.
**Nada de donaciones ni pagos:** CIG no lo permite en proyectos de fans. Revisa sus directrices antes de anunciar el
proyecto.

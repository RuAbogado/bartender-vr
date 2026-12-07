# Bartender VR – Proyecto Integrador

Simulador de gestión / acción en primera persona ambientado en un bar coreano de noche.
Plataforma objetivo: **Meta Quest 3** (VR, APK Android); también se juega en PC en modo escritorio y en WebGL.

## Estructura del repositorio

| Carpeta | Descripción | Unity |
|---|---|---|
| `BartenderApp/` | **Versión más reciente.** Incluye `web/` (build WebGL + `Dockerfile`/`Caddyfile` para desplegarlo). | 6000.3.28f1 |
| `Bartender/` | Versión VR anterior, con el SDK de Oculus/Meta y la configuración de VR. | 6000.6.0f1 |

Cada proyecto trae su propio `GDD.md` (documento de diseño) y `GUIA_DEFENSA.md`.

## Cómo abrirlo

1. Instala la versión de Unity indicada en la tabla (Unity Hub → Installs).
2. Unity Hub → **Add project from disk** → selecciona `BartenderApp/` o `Bartender/`.
3. La primera vez Unity regenera `Library/` (tarda varios minutos).

## Qué no está en el repo

`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Builds/`, los `.csproj/.sln` y los `.apk`:
son archivos generados que Unity reconstruye solo.

# Mixtape

Aplicación portable y minimalista para Windows diseñada para descargar álbumes, playlists y pistas de YouTube Music en **MP3 (máxima calidad V0)** con **carátula cuadrada 1:1 incrustada**, metadatos y carpeta organizada — sin instalación y sin dejar rastro en el PC.

## Características

- **100% Portable**: ejecutable nativo WPF (.NET Framework 4.x) en un único archivo (`~145 KB`) que no extrae nada en `%TEMP%` ni escribe en el Registro o `AppData`.
- **Detección previa del disco**: previsualiza carátula, título, artista, año, duración total y listado completo de pistas antes de descargar.
- **Descarga en MP3 con carátula 1:1**: extrae el mejor audio disponible en MP3 (`--audio-quality 0`), recorta la carátula a formato cuadrado (`crop=ih:ih`), la incrusta en cada pista y guarda `cover.jpg` en la carpeta del álbum (limpiando carpetas temporales de miniatura).
- **Auto-descarga inicial**: si `yt-dlp.exe` o `ffmpeg.exe` / `ffprobe.exe` no están presentes en la carpeta portable ni en el sistema, **Mixtape** los descarga automáticamente desde sus repositorios oficiales en GitHub al iniciar.
- **Actualizador integrado**: comprueba y actualiza `yt-dlp.exe` desde `yt-dlp/yt-dlp` con verificación SHA-256.
- **Acceso rápido a YouTube Music**: botón directo para abrir `https://music.youtube.com/explore` en tu navegador.

## Uso rápido (para usuarios)

1. Descarga `Mixtape.exe` desde la pestaña **[Releases](../../releases)**.
2. Colócalo en una carpeta (por ejemplo, en un pendrive).
3. Ábrelo: la primera vez descargará automáticamente `yt-dlp` y `FFmpeg` dentro de esa misma carpeta.
4. Pega la URL de un álbum o playlist, pulsa **Detectar disco** y luego **Descargar CD**.

## Compilación desde el código fuente

Requiere Windows 10/11 (incluye el compilador `csc.exe` de .NET Framework 4.x de serie):

```powershell
powershell -ExecutionPolicy Bypass -File .\src\build.ps1
```

Esto generará `Mixtape.exe` en la raíz del proyecto.

## Créditos y dependencias externas

- [yt-dlp](https://github.com/yt-dlp/yt-dlp) (Unlicense) — motor de extracción y descarga.
- [yt-dlp/FFmpeg-Builds](https://github.com/yt-dlp/FFmpeg-Builds) — compilaciones portables de FFmpeg/FFprobe para Windows (descargadas bajo demanda en tiempo de ejecución).

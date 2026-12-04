//! Journey Studio desktop shell.
//!
//! Deliberately thin: it owns the window, keeps a single instance, launches the .NET API as a
//! sidecar, waits for its `READY <url> token=<t>` line, points the window at it, and shuts the
//! sidecar down on quit. Everything else lives in the API and the web UI.

use std::io::{Read, Write};
use std::net::{TcpStream, ToSocketAddrs};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use serde::Deserialize;
use tauri::{AppHandle, Manager, RunEvent, Url};
use tauri_plugin_dialog::{DialogExt, MessageDialogKind};
use tauri_plugin_shell::process::{CommandChild, CommandEvent};
use tauri_plugin_shell::ShellExt;

const READY_TIMEOUT: Duration = Duration::from_secs(60);
const SHUTDOWN_GRACE: Duration = Duration::from_secs(5);
const MAIN_WINDOW: &str = "main";

/// White-label settings shared with the API and the web UI (repo root `app.config.json`).
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct AppConfig {
    app_data_folder: String,
}

fn app_config() -> AppConfig {
    serde_json::from_str(include_str!("../../../../app.config.json")).expect("app.config.json is valid JSON")
}

#[derive(Default)]
struct Sidecar {
    child: Mutex<Option<CommandChild>>,
    /// (base url, token) once the API reported READY.
    endpoint: Mutex<Option<(String, String)>>,
    ready: AtomicBool,
    stopping: AtomicBool,
    exited: Arc<AtomicBool>,
}

/// Parses `READY http://127.0.0.1:53817 token=abc`.
fn parse_ready(line: &str) -> Option<(String, String)> {
    let rest = line.trim().strip_prefix("READY ")?;
    let (url, token) = rest.split_once(" token=")?;
    if !(url.starts_with("http://127.0.0.1:") || url.starts_with("http://localhost:")) || token.is_empty() {
        return None;
    }
    Some((url.trim_end_matches('/').to_string(), token.trim().to_string()))
}

fn start_sidecar(app: &AppHandle) -> Result<(), Box<dyn std::error::Error>> {
    let data_dir = app.path().data_dir()?.join(app_config().app_data_folder);
    let parent_pid = std::process::id().to_string();
    let data_dir_arg = data_dir.to_string_lossy().to_string();

    let (mut rx, child) = app
        .shell()
        .sidecar("journey-api")?
        .args(["--port", "0", "--parent-pid", parent_pid.as_str(), "--app-data", data_dir_arg.as_str()])
        .spawn()?;

    let state = app.state::<Sidecar>();
    *state.child.lock().unwrap() = Some(child);
    let exited = state.exited.clone();

    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        while let Some(event) = rx.recv().await {
            match event {
                CommandEvent::Stdout(bytes) => {
                    for line in String::from_utf8_lossy(&bytes).lines() {
                        if let Some((url, token)) = parse_ready(line) {
                            on_ready(&handle, url, token);
                        }
                    }
                }
                CommandEvent::Stderr(bytes) => {
                    eprintln!("[journey-api] {}", String::from_utf8_lossy(&bytes).trim_end());
                }
                CommandEvent::Terminated(payload) => {
                    exited.store(true, Ordering::SeqCst);
                    on_terminated(&handle, payload.code);
                    break;
                }
                _ => {}
            }
        }
    });

    // Give up waiting after a while and tell the user what to do.
    let handle = app.clone();
    std::thread::spawn(move || {
        std::thread::sleep(READY_TIMEOUT);
        let state = handle.state::<Sidecar>();
        if !state.ready.load(Ordering::SeqCst) && !state.stopping.load(Ordering::SeqCst) {
            show_startup_error(
                &handle,
                "This is taking longer than it should.",
                "Close the app and open it again. If it keeps happening, restart your computer.",
            );
        }
    });

    Ok(())
}

fn on_ready(app: &AppHandle, url: String, token: String) {
    let state = app.state::<Sidecar>();
    *state.endpoint.lock().unwrap() = Some((url.clone(), token.clone()));
    state.ready.store(true, Ordering::SeqCst);

    if let (Some(window), Ok(target)) = (app.get_webview_window(MAIN_WINDOW), Url::parse(&format!("{url}/?t={token}"))) {
        let _ = window.navigate(target);
    }
}

fn on_terminated(app: &AppHandle, code: Option<i32>) {
    let state = app.state::<Sidecar>();
    if state.stopping.load(Ordering::SeqCst) {
        return; // normal quit
    }

    eprintln!("[journey-api] exited unexpectedly (code {code:?})");
    if !state.ready.load(Ordering::SeqCst) {
        show_startup_error(
            app,
            "The app couldn't start.",
            "Close this window and open the app again. If it keeps happening, restart your computer.",
        );
    } else {
        // The UI is no longer backed by anything: explain, then quit cleanly.
        let handle = app.clone();
        app.dialog()
            .message("The app's background service stopped unexpectedly. Your work is saved. Open the app again to continue.")
            .title("The app needs to restart")
            .kind(MessageDialogKind::Error)
            .show(move |_| handle.exit(1));
    }
}

fn show_startup_error(app: &AppHandle, title: &str, detail: &str) {
    if let Some(window) = app.get_webview_window(MAIN_WINDOW) {
        let script = format!(
            "window.showStartupError && window.showStartupError({}, {})",
            serde_json::to_string(title).unwrap_or_default(),
            serde_json::to_string(detail).unwrap_or_default()
        );
        let _ = window.eval(&script);
    }
}

/// Asks the API to shut down gracefully, then kills it if it hasn't exited in time.
fn stop_sidecar(app: &AppHandle) {
    let state = app.state::<Sidecar>();
    if state.stopping.swap(true, Ordering::SeqCst) {
        return;
    }
    let Some(child) = state.child.lock().unwrap().take() else { return };

    if let Some((url, token)) = state.endpoint.lock().unwrap().clone() {
        if let Err(e) = post_shutdown(&url, &token) {
            eprintln!("[journey-api] graceful shutdown request failed: {e}");
        }
    }

    let deadline = Instant::now() + SHUTDOWN_GRACE;
    while !state.exited.load(Ordering::SeqCst) && Instant::now() < deadline {
        std::thread::sleep(Duration::from_millis(100));
    }
    if !state.exited.load(Ordering::SeqCst) {
        let _ = child.kill();
    }
}

/// Minimal HTTP/1.1 POST so the shell needs no HTTP client dependency.
fn post_shutdown(url: &str, token: &str) -> std::io::Result<()> {
    let parsed = Url::parse(url).map_err(|e| std::io::Error::new(std::io::ErrorKind::InvalidInput, e))?;
    let host = parsed.host_str().unwrap_or("127.0.0.1").to_string();
    let port = parsed.port().unwrap_or(80);
    let addr = (host.as_str(), port)
        .to_socket_addrs()?
        .next()
        .ok_or_else(|| std::io::Error::new(std::io::ErrorKind::NotFound, "no address"))?;

    let mut stream = TcpStream::connect_timeout(&addr, Duration::from_secs(2))?;
    stream.set_read_timeout(Some(Duration::from_secs(2)))?;
    write!(
        stream,
        "POST /api/system/shutdown HTTP/1.1\r\nHost: {host}:{port}\r\nX-Journey-Token: {token}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
    )?;
    let mut buf = [0u8; 128];
    let _ = stream.read(&mut buf);
    Ok(())
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let mut builder = tauri::Builder::default();

    // Must be registered first: a second launch focuses the existing window instead.
    #[cfg(desktop)]
    {
        builder = builder.plugin(tauri_plugin_single_instance::init(|app, _args, _cwd| {
            if let Some(window) = app.get_webview_window(MAIN_WINDOW) {
                let _ = window.unminimize();
                let _ = window.show();
                let _ = window.set_focus();
            }
        }));
    }

    builder
        .plugin(tauri_plugin_shell::init())
        .plugin(tauri_plugin_dialog::init())
        .manage(Sidecar::default())
        .setup(|app| {
            // Developer mode: `scripts/dev --tauri` runs the API and Vite itself and sets this.
            if cfg!(debug_assertions) {
                if let Ok(dev_url) = std::env::var("JOURNEY_DEV_URL") {
                    if let (Some(window), Ok(url)) = (app.get_webview_window(MAIN_WINDOW), Url::parse(&dev_url)) {
                        let _ = window.navigate(url);
                    }
                    return Ok(());
                }
            }

            if let Err(e) = start_sidecar(app.handle()) {
                eprintln!("failed to start sidecar: {e}");
                show_startup_error(
                    app.handle(),
                    "The app couldn't start.",
                    "Part of the app is missing. Please reinstall it from the original download.",
                );
            }
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("error while building the app")
        .run(|app, event| {
            if let RunEvent::Exit = event {
                stop_sidecar(app);
            }
        });
}

#[cfg(test)]
mod tests {
    use super::parse_ready;

    #[test]
    fn parses_ready_line() {
        assert_eq!(
            parse_ready("READY http://127.0.0.1:53817 token=abc123\r"),
            Some(("http://127.0.0.1:53817".into(), "abc123".into()))
        );
    }

    #[test]
    fn rejects_non_loopback_and_noise() {
        assert_eq!(parse_ready("READY http://example.com:80 token=x"), None);
        assert_eq!(parse_ready("info: starting"), None);
        assert_eq!(parse_ready("READY http://127.0.0.1:1 token="), None);
    }

    #[test]
    fn app_config_parses() {
        assert!(!super::app_config().app_data_folder.is_empty());
    }
}

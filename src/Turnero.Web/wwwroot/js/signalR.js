/// <reference path="https://cdnjs.cloudflare.com/ajax/libs/microsoft-signalr/9.0.6/signalr.min.js" />
/// <reference path="../js/turn.js" />

// connection
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/TurnsTableHub")
    .withAutomaticReconnect({
        // reintenta indefinidamente: 0s, 2s, 5s, 10s y luego cada 30s
        nextRetryDelayInMilliseconds: ctx => [0, 2000, 5000, 10000][ctx.previousRetryCount] ?? 30000
    })
    .configureLogging(signalR.LogLevel.Information)
    .build();

// helpers
const todayISO_DDMMYYYY = () => {
    const now = new Date();
    return now.toLocaleDateString("es-AR"); // dd/mm/yyyy
};

// unified notification
function notifyIfForToday(user, message, dateStr) {
    const today = todayISO_DDMMYYYY();
    if (dateStr !== today) return;

    if (!("Notification" in window)) {
        AppUtils.showToast("info", "Este navegador no soporta notificaciones web");
        return;
    }

    const doNotify = () =>
        new Notification(`${user} Hay nuevos turnos`, {
            body: message,
            icon: "/favicon.ico"
        });

    if (Notification.permission === "granted") {
        doNotify();
    } else if (Notification.permission !== "denied") {
        Notification.requestPermission().then(p => p === "granted" && doNotify());
    }
}

// server -> this client only
connection.on("UpdateTableDirected", (user, message, date) => {
    notifyIfForToday(user, message, date);
    window.reloadTurnsTable();
});

// server -> everyone
connection.on("UpdateTable", () => {
    window.reloadTurnsTable();
});

// connect
let starting = null;
function startConnection() {
    if (connection.state !== signalR.HubConnectionState.Disconnected) return Promise.resolve();
    if (starting) return starting;
    starting = connection.start()
        .then(() => window.reloadTurnsTable && window.reloadTurnsTable())
        .catch(err => {
            console.error(err);
            setTimeout(startConnection, 5000);
        })
        .finally(() => { starting = null; });
    return starting;
}

// si se agotó la reconexión automática, volver a iniciar
connection.onclose(() => setTimeout(startConnection, 5000));

// refrescar los datos perdidos tras reconectar
connection.onreconnected(() => window.reloadTurnsTable && window.reloadTurnsTable());

// al volver a la pestaña o recuperar la red, reconectar si hace falta
document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") startConnection();
});
window.addEventListener("online", startConnection);

startConnection();

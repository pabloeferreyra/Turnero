$(function () {
    var tdate = new Date();
    var dd = tdate.getDate(); //yields day
    var MM = tdate.getMonth() + 1; //yields month
    var yyyy = tdate.getFullYear(); //yields year
    var h = tdate.getHours();
    var m = tdate.getMinutes();
    if (h < 10) {
        h = '0' + h;
    }

    if (m < 10) {
        m = '0' + m;
    }

    if (dd < 10) {
        dd = '0' + dd;
    }

    if (MM < 10) {
        MM = '0' + MM;
    }
    var currentDate = yyyy + "-" + MM + "-" + dd;
    var time = h + ":" + m;
});

(() => {
    const storageKey = 'turnero-sidebar-collapsed';
    const shell = document.querySelector('.app-shell--signed-in');
    const sidebar = document.getElementById('appSidebar');
    const collapseToggle = document.querySelector('[data-sidebar-toggle]');
    const mobileToggle = document.getElementById('appSidebarMobileToggle');

    if (!shell || !sidebar || !collapseToggle) return;

    function setCollapsed(collapsed) {
        shell.classList.toggle('app-shell--sidebar-collapsed', collapsed);
        collapseToggle.setAttribute('aria-expanded', String(!collapsed));
        collapseToggle.setAttribute('aria-label', collapsed ? 'Expandir menú' : 'Contraer menú');
        collapseToggle.title = collapsed ? 'Expandir menú' : 'Contraer menú';
        collapseToggle.querySelector('i').className = `bi ${collapsed ? 'bi-chevron-double-right' : 'bi-chevron-double-left'}`;
    }

    try {
        setCollapsed(window.localStorage.getItem(storageKey) === 'true');
    } catch (error) {
        console.warn('No se pudo leer la preferencia del menú lateral.', error);
    }

    collapseToggle.addEventListener('click', () => {
        const collapsed = !shell.classList.contains('app-shell--sidebar-collapsed');
        setCollapsed(collapsed);
        try {
            window.localStorage.setItem(storageKey, String(collapsed));
        } catch (error) {
            console.warn('No se pudo guardar la preferencia del menú lateral.', error);
        }
    });

    sidebar.addEventListener('shown.bs.offcanvas', () => {
        mobileToggle?.setAttribute('aria-expanded', 'true');
    });
    sidebar.addEventListener('hidden.bs.offcanvas', () => {
        mobileToggle?.setAttribute('aria-expanded', 'false');
    });
})();

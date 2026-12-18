/*
 * Voltia CRM · comportamiento de la interfaz (tema, menú lateral, atajos, accesibilidad y tablas en fichas).
 * No contiene lógica de negocio: solo presentación.
 */
(function () {
    "use strict";

    var CLAVE_TEMA = "voltia.tema";
    var CLAVE_MENU = "voltia.menu";
    var MQ_MOVIL = window.matchMedia("(max-width: 1060px)");
    var html = document.documentElement;

    function leer(clave) {
        try { return window.localStorage.getItem(clave); } catch (e) { return null; }
    }

    function guardar(clave, valor) {
        try { window.localStorage.setItem(clave, valor); } catch (e) { /* sin almacenamiento */ }
    }

    function temaActual() {
        return leer(CLAVE_TEMA) === "dark" ? "dark" : "light";
    }

    function aplicarTema(tema) {
        if (html.getAttribute("data-mode") !== tema) html.setAttribute("data-mode", tema);
        if (html.getAttribute("data-bs-theme") !== tema) html.setAttribute("data-bs-theme", tema);
    }

    function aplicarMenu() {
        var colapsado = leer(CLAVE_MENU) === "collapsed";
        var valor = colapsado ? "collapsed" : "expanded";
        if (html.getAttribute("data-sidebar") !== valor) html.setAttribute("data-sidebar", valor);
        window.requestAnimationFrame(prepararEstados);
    }

    function aplicarEstado() {
        aplicarTema(temaActual());
        aplicarMenu();
    }

    function menuMovilAbierto() {
        return html.getAttribute("data-menu") === "open";
    }

    function abrirMenuMovil() {
        html.setAttribute("data-menu", "open");
        var cierre = document.querySelector("#app-sidebar a, #app-sidebar button, #app-sidebar summary");
        if (cierre) cierre.focus({ preventScroll: true });
    }

    function cerrarMenu() {
        if (!menuMovilAbierto()) return;
        html.removeAttribute("data-menu");
        var boton = document.querySelector(".hd-toggle");
        if (boton) boton.focus({ preventScroll: true });
    }

    function alternarMenu() {
        if (MQ_MOVIL.matches) {
            if (menuMovilAbierto()) cerrarMenu(); else abrirMenuMovil();
            return;
        }
        guardar(CLAVE_MENU, leer(CLAVE_MENU) === "collapsed" ? "expanded" : "collapsed");
        aplicarMenu();
    }

    function alternarTema() {
        var nuevo = temaActual() === "dark" ? "light" : "dark";
        guardar(CLAVE_TEMA, nuevo);
        aplicarTema(nuevo);
    }

    function enfocarBuscador() {
        var campo = document.getElementById("buscador-global");
        if (!campo) return;
        if (campo.offsetParent === null) {
            var alternar = document.querySelector(".hd-search-toggle");
            if (alternar) alternar.click();
            window.setTimeout(function () {
                var segundo = document.getElementById("buscador-global");
                if (segundo) segundo.focus();
            }, 60);
            return;
        }
        campo.focus();
        campo.select();
    }

    function cerrarBuscadorSiAbierto(evento) {
        var resultados = document.querySelector(".hd-results");
        var campo = document.getElementById("buscador-global");
        if (!resultados || !campo) return false;
        if (evento && evento.target && evento.target.closest && evento.target.closest(".hd-search")) return false;
        campo.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
        return true;
    }

    /* ----- Acciones delegadas ----- */
    document.addEventListener("click", function (evento) {
        var destino = evento.target instanceof Element ? evento.target : null;
        if (!destino) return;

        var accion = destino.closest("[data-voltia-action]");
        if (accion) {
            var nombre = accion.getAttribute("data-voltia-action");
            if (nombre === "alternar-menu") alternarMenu();
            else if (nombre === "cerrar-menu") cerrarMenu();
            else if (nombre === "alternar-tema") alternarTema();
            else if (nombre === "estados-anteriores" || nombre === "estados-siguientes") {
                var seccion = accion.closest(".home-flow");
                var rail = seccion && seccion.querySelector(".home-state-rail");
                if (rail) desplazarEstados(rail, nombre === "estados-anteriores" ? -1 : 1);
            }
            else if (nombre === "volti") {
                cerrarMenu();
                var lanzador = document.querySelector(".volti-launcher");
                if (lanzador) lanzador.click();
            }
            else if (nombre === "pantalla-completa") {
                var escenario = accion.closest("[data-fullscreen-target]");
                if (escenario) {
                    if (document.fullscreenElement) document.exitFullscreen();
                    else if (escenario.requestFullscreen) escenario.requestFullscreen();
                }
            }
            return;
        }

        if (menuMovilAbierto() && destino.closest("#app-sidebar a[href]")) {
            window.setTimeout(cerrarMenu, 0);
            return;
        }

        var cabeceraFiltros = destino.closest(".card > .card-header");
        if (cabeceraFiltros && cabeceraFiltros.querySelector(".bi-funnel") && window.matchMedia("(max-width: 620px)").matches) {
            alternarFiltros(cabeceraFiltros);
            return;
        }

        cerrarBuscadorSiAbierto(evento);
    });

    function alternarFiltros(cabecera) {
        var tarjeta = cabecera.parentElement;
        var abierto = tarjeta.classList.toggle("filtros-abiertos");
        cabecera.setAttribute("aria-expanded", abierto ? "true" : "false");
    }

    function prepararFiltros() {
        var movil = window.matchMedia("(max-width: 620px)").matches;
        document.querySelectorAll(".card > .card-header").forEach(function (cabecera) {
            if (!cabecera.querySelector(".bi-funnel")) return;
            if (movil) {
                if (!cabecera.hasAttribute("tabindex")) {
                    cabecera.setAttribute("role", "button");
                    cabecera.setAttribute("tabindex", "0");
                    cabecera.setAttribute("aria-expanded", cabecera.parentElement.classList.contains("filtros-abiertos") ? "true" : "false");
                    cabecera.addEventListener("keydown", function (e) {
                        if (e.key === "Enter" || e.key === " ") { e.preventDefault(); alternarFiltros(cabecera); }
                    });
                }
            } else if (cabecera.hasAttribute("tabindex")) {
                cabecera.removeAttribute("role");
                cabecera.removeAttribute("tabindex");
                cabecera.removeAttribute("aria-expanded");
            }
        });
    }

    /* ----- Teclado ----- */
    document.addEventListener("keydown", function (evento) {
        if ((evento.ctrlKey || evento.metaKey) && !evento.altKey && !evento.shiftKey && evento.key.toLowerCase() === "k") {
            evento.preventDefault();
            enfocarBuscador();
            return;
        }

        if (evento.key !== "Escape") return;

        var modal = document.querySelector(".modal.show.d-block, .modal.show[style*='display: block']");
        if (modal) {
            var cierre = modal.querySelector("[data-voltia-close], .btn-close, .modal-header button[aria-label='Cerrar'], .modal-footer .btn-secondary, .modal-footer .btn-outline-secondary");
            if (cierre) {
                evento.preventDefault();
                cierre.click();
            }
            return;
        }

        if (menuMovilAbierto()) {
            evento.preventDefault();
            cerrarMenu();
        }
    });

    /* ----- Foco: volver al control de origen al cerrar un diálogo ----- */
    var origenesFoco = [];

    function seguirDialogos(mutaciones) {
        for (var i = 0; i < mutaciones.length; i++) {
            var m = mutaciones[i];
            m.addedNodes.forEach(function (nodo) {
                if (nodo.nodeType !== 1) return;
                var modal = nodo.matches && nodo.matches(".modal.show") ? nodo : (nodo.querySelector ? nodo.querySelector(".modal.show") : null);
                if (!modal) return;
                var origen = document.activeElement;
                origenesFoco.push({ modal: modal, origen: origen && origen !== document.body ? origen : null });
                window.setTimeout(function () {
                    var primero = modal.querySelector("[autofocus], input:not([type=hidden]):not([disabled]), select, textarea, .btn-close");
                    if (primero && modal.isConnected && !modal.contains(document.activeElement)) primero.focus({ preventScroll: true });
                }, 30);
            });
            m.removedNodes.forEach(function (nodo) {
                if (nodo.nodeType !== 1) return;
                for (var j = origenesFoco.length - 1; j >= 0; j--) {
                    var registro = origenesFoco[j];
                    if (registro.modal === nodo || (nodo.contains && nodo.contains(registro.modal))) {
                        origenesFoco.splice(j, 1);
                        if (registro.origen && registro.origen.isConnected) registro.origen.focus({ preventScroll: true });
                    }
                }
            });
        }
    }

    /* ----- Tablas: etiquetas visibles en las fichas de móvil ----- */
    var etiquetadoPendiente = false;

    function etiquetarTabla(tabla) {
        var cabeceras = tabla.querySelectorAll("thead > tr:last-child > th");
        if (!cabeceras.length) return;
        if (tabla.querySelector("thead th[colspan], tbody td[rowspan]")) return;
        var textos = [];
        cabeceras.forEach(function (th) { textos.push((th.textContent || "").replace(/\s+/g, " ").trim()); });
        var hayEtiquetas = false;
        tabla.querySelectorAll("tbody > tr").forEach(function (fila) {
            var celdas = fila.children;
            if (celdas.length === 1 && celdas[0].hasAttribute("colspan")) return;
            for (var i = 0; i < celdas.length && i < textos.length; i++) {
                var celda = celdas[i];
                if (celda.tagName !== "TD" && celda.tagName !== "TH") continue;
                if (!celda.hasAttribute("data-label")) celda.setAttribute("data-label", textos[i]);
                hayEtiquetas = true;
            }
        });
        if (hayEtiquetas) tabla.classList.add("tabla-fichas");
    }

    function etiquetarTablas() {
        etiquetadoPendiente = false;
        document.querySelectorAll(".content-wrapper table, .modal table").forEach(function (tabla) {
            if (tabla.classList.contains("no-fichas")) return;
            if (!tabla.querySelector("tbody td:not([data-label])")) return;
            etiquetarTabla(tabla);
        });
    }

    function programarEtiquetado() {
        if (etiquetadoPendiente) return;
        etiquetadoPendiente = true;
        window.requestAnimationFrame(function () {
            etiquetarTablas();
            prepararFiltros();
            prepararEstados();
        });
    }

    function actualizarEstados(rail) {
        var tarjetas = rail.children;
        if (!tarjetas.length) return;
        var slots = parseInt(getComputedStyle(rail).getPropertyValue("--slots"), 10) || 1;
        var paso = tarjetas.length > 1 ? tarjetas[1].offsetLeft - tarjetas[0].offsetLeft : rail.clientWidth;
        var primero = Math.min(Math.max(0, tarjetas.length - slots), Math.round(rail.scrollLeft / paso)) + 1;
        var ultimo = Math.min(primero + slots - 1, tarjetas.length);
        var seccion = rail.closest(".home-flow");
        var rango = seccion.querySelector("[data-state-range]");
        var texto = primero + (ultimo > primero ? "–" + ultimo : "") + " de " + tarjetas.length;
        if (rango.textContent !== texto) rango.textContent = texto;
        seccion.querySelectorAll("[data-voltia-action]").forEach(function (boton) {
            boton.hidden = rail.scrollWidth <= rail.clientWidth + 2;
            boton.disabled = boton.dataset.voltiaAction === "estados-anteriores"
                ? rail.scrollLeft <= 2 : rail.scrollLeft + rail.clientWidth >= rail.scrollWidth - 2;
        });
    }

    function desplazarEstados(rail, direccion) {
        var paso = rail.children.length > 1 ? rail.children[1].offsetLeft - rail.children[0].offsetLeft : rail.clientWidth;
        var slots = parseInt(getComputedStyle(rail).getPropertyValue("--slots"), 10) || 1;
        rail.scrollBy({ left: direccion * paso * slots, behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "instant" : "smooth" });
    }

    function prepararEstados() {
        document.querySelectorAll(".home-state-rail").forEach(function (rail) {
            if (!rail.dataset.preparado) {
                rail.dataset.preparado = "true";
                rail.addEventListener("scroll", function () { actualizarEstados(rail); }, { passive: true });
                rail.addEventListener("keydown", function (e) {
                    if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(e.key)) return;
                    e.preventDefault();
                    if (e.key === "Home" || e.key === "End") rail.scrollTo({ left: e.key === "Home" ? 0 : rail.scrollWidth, behavior: "instant" });
                    else desplazarEstados(rail, e.key === "ArrowLeft" ? -1 : 1);
                });
            }
            actualizarEstados(rail);
        });
    }

    window.addEventListener("resize", prepararEstados);

    /* ----- Observadores ----- */
    var observador = new MutationObserver(function (mutaciones) {
        seguirDialogos(mutaciones);
        programarEtiquetado();
    });

    var vigilanteAtributos = new MutationObserver(function () {
        if (html.getAttribute("data-mode") !== temaActual() || html.getAttribute("data-bs-theme") !== temaActual() || !html.hasAttribute("data-sidebar")) {
            aplicarEstado();
        }
    });

    function iniciar() {
        aplicarEstado();
        observador.observe(document.body, { childList: true, subtree: true });
        programarEtiquetado();
    }

    aplicarEstado();
    vigilanteAtributos.observe(html, { attributes: true, attributeFilter: ["data-mode", "data-bs-theme", "data-sidebar"] });
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", iniciar); else iniciar();

    document.addEventListener("enhancedload", function () {
        aplicarEstado();
        cerrarMenu();
        programarEtiquetado();
    });

    MQ_MOVIL.addEventListener("change", function () {
        if (!MQ_MOVIL.matches) html.removeAttribute("data-menu");
    });

    window.voltiaUi = {
        cerrarMenu: function () { if (menuMovilAbierto()) html.removeAttribute("data-menu"); },
        alternarTema: alternarTema
    };
})();

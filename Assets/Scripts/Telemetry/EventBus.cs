using System;
using System.Collections.Generic;

namespace SCTelemetry.Telemetry
{
    /// <summary>
    /// Bus de eventos con suscripción por tipo. Pensado para usarse desde un único hilo
    /// (en Unity, el hilo principal: TelemetryHub vacía la cola del pipeline en Update y publica aquí).
    /// </summary>
    public sealed class EventBus
    {
        private readonly Dictionary<Type, List<Action<TelemetryEvent>>> _handlers = new Dictionary<Type, List<Action<TelemetryEvent>>>();

        /// <summary>Todos los eventos, sea cual sea su tipo.</summary>
        public event Action<TelemetryEvent> AnyEvent;

        /// <summary>Un suscriptor lanzó una excepción (el resto de suscriptores sí recibe el evento).</summary>
        public event Action<TelemetryEvent, Exception> HandlerFailed;

        /// <summary>Suscribe a un tipo concreto. Desecha el valor devuelto para cancelar la suscripción.</summary>
        public IDisposable Subscribe<T>(Action<T> handler) where T : TelemetryEvent
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            if (!_handlers.TryGetValue(typeof(T), out var list))
                _handlers[typeof(T)] = list = new List<Action<TelemetryEvent>>();
            Action<TelemetryEvent> wrapper = e => handler((T)e);
            list.Add(wrapper);
            return new Subscription(() => list.Remove(wrapper));
        }

        public void Publish(TelemetryEvent evt)
        {
            if (evt == null) return;

            if (_handlers.TryGetValue(evt.GetType(), out var list) && list.Count > 0)
            {
                // Copia: un suscriptor puede darse de baja durante el reparto.
                foreach (var h in list.ToArray())
                {
                    try { h(evt); }
                    catch (Exception ex) { HandlerFailed?.Invoke(evt, ex); }
                }
            }

            var any = AnyEvent;
            if (any == null) return;
            foreach (Action<TelemetryEvent> h in any.GetInvocationList())
            {
                try { h(evt); }
                catch (Exception ex) { HandlerFailed?.Invoke(evt, ex); }
            }
        }

        private sealed class Subscription : IDisposable
        {
            private Action _dispose;
            public Subscription(Action dispose) { _dispose = dispose; }
            public void Dispose()
            {
                _dispose?.Invoke();
                _dispose = null;
            }
        }
    }
}

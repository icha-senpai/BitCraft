using BitCraft.Spacetime;
using Motion;
using RishUI;
using RishUI.MemoryManagement;
using Sappy;
using SpacetimeDB;

namespace BitCraft.UI.Randy
{
    public partial class XPNotifications : RishElement<XPNotificationsProps, XPNotificationsState>, IMountingListener, IPropsListener
    {
        public enum Position { HUD, NameTag }

        private const float CardDuration = 1.25f;
        private const float IdleTimeout = 3f;
        private CountdownId CardTimer { get; set; }
        private CountdownId IdleTimer { get; set; }

        void IMountingListener.ElementDidMount()
        {
            SpacetimeService.conn.Db.ExperienceState.OnUpdate += Sappy.OnExperienceUpdate;
            UserPrefs.ShowExperienceBarOnCharacter.ValueChanged += Sappy.OnPositionPrefChanged;
        }
        void IMountingListener.ElementWillUnmount()
        {
            SpacetimeService.conn.Db.ExperienceState.OnUpdate -= Sappy.OnExperienceUpdate;
            UserPrefs.ShowExperienceBarOnCharacter.ValueChanged -= Sappy.OnPositionPrefChanged;
            CardTimer.Stop();
            IdleTimer.Stop();
            if (Props.position == Position.HUD && State.currentNotification != null)
            {
                PopupEvents.RaiseCloseEvent(PopupType.GainedXPNotification);
            }
        }

        void IPropsListener.PropsDidChange()
        {
            OnPositionPrefChanged(UserPrefs.ShowExperienceBarOnCharacter);
        }
        void IPropsListener.PropsWillChange() { }

        protected override Element Render()
        {
            if (State.currentNotification == null || (Props.position == Position.NameTag && !State.show)) return Element.Null;

            var notification = State.currentNotification.Value;

            return Notification.Create(
                key: (ulong)notification.skillId,
                className: Props.position switch
                {
                    Position.HUD => new ClassName
                    {
                        "xp-hud-notification",
                        State.show
                            ? "xp-hud-bar-notification"
                            : null,
                        "position-absolute"
                    },
                    Position.NameTag => new ClassName
                    {
                        "name-tag-xp-bar",
                        "mt-2"
                    }
                },
                type: Props.position switch
                {
                    Position.HUD => State.show
                        ? Notification.Type.FullHUD
                        : Notification.Type.CompressedHUD,
                    Position.NameTag => Notification.Type.NameTag
                },
                skillId: notification.skillId,
                startValue: notification.startValue,
                targetValue: notification.targetValue);
        }

        [SapTarget(typeof(RemoteTableHandle<EventContext, ExperienceState>.UpdateEventHandler))]
        private void OnExperienceUpdate(EventContext dbEvent, ExperienceState oldState, ExperienceState newState)
        {
            if (Player.LocalEntityId != newState.EntityId || (Props.position == Position.NameTag && !State.show)) return;

            var oldStacks = oldState.ExperienceStacks;
            var newStacks = newState.ExperienceStacks;
            var wasShowing = State.currentNotification != null;
            var gainedExperience = false;
            for (int i = 0, n = newStacks.Count; i < n; i++)
            {
                var oldXp = oldStacks[i];
                var newXp = newStacks[i];

                if (oldXp.Quantity >= newXp.Quantity)
                {
                    continue;
                }

                Enqueue(new NotificationDetails
                {
                    skillId = newXp.SkillId,
                    startValue = oldXp.Quantity,
                    targetValue = newXp.Quantity
                });
                gainedExperience = true;
            }

            if (gainedExperience)
            {
                IdleTimer.Stop();
                IdleTimer = DoMotion.Countdown(IdleTimeout, Sappy.Clear);
                if (Props.position == Position.HUD && ShouldPlayXpSound(dbEvent, wasShowing))
                {
                    PopupEvents.RaiseOpenEvent(PopupType.GainedXPNotification);
                }
            }
        }

        private static bool ShouldPlayXpSound(EventContext dbEvent, bool wasShowing) =>
            dbEvent?.Event is Event<Reducer>.Reducer { ReducerEvent: { Reducer: Reducer.Extract extract } }
                ? RequestManager.Shared.TryConsumeExtractionXpSound(extract.Request)
                : !wasShowing;

        [SapTarget]
        private void OnPositionPrefChanged(bool newValue)
        {
            SetShow(Props.position == Position.HUD ? !newValue : newValue);
            if (Props.position == Position.NameTag && !newValue)
            {
                Clear();
            }
        }

        private void Enqueue(NotificationDetails notification)
        {
            using (ManagedContext.New())
            {
                var notifications = new RishList<NotificationDetails> { State.notifications };

                var existingIndex = 0;
                while (existingIndex < notifications.Count && notifications[existingIndex].skillId != notification.skillId)
                {
                    existingIndex++;
                }

                if (existingIndex < notifications.Count)
                {
                    notifications[existingIndex] = new NotificationDetails
                    {
                        skillId = notification.skillId,
                        startValue = notifications[existingIndex].startValue,
                        targetValue = notification.targetValue
                    };
                }
                else
                {
                    notifications.Add(notification);
                }

                SetNotifications(notifications);
                if (State.currentNotification == null)
                {
                    Dequeue();
                }
            }
        }

        [SapTarget]
        private void Dequeue()
        {
            CardTimer.Stop();
            if (State.notifications.Count <= 0)
            {
                Clear();
                return;
            }
            SetCurrentNotification(State.notifications[0]);

            using (ManagedContext.New())
            {
                var notifications = new RishList<NotificationDetails>();
                for (int i = 1, n = State.notifications.Count; i < n; i++)
                {
                    notifications.Add(State.notifications[i]);
                }
                SetNotifications(notifications);
            }

            CardTimer = DoMotion.Countdown(CardDuration, Sappy.Dequeue);
        }

        [SapTarget]
        private void Clear()
        {
            CardTimer.Stop();
            IdleTimer.Stop();
            var wasShowing = State.currentNotification != null;
            SetCurrentNotification(null);
            using (ManagedContext.New())
            {
                SetNotifications(new RishList<NotificationDetails>());
            }
            if (Props.position == Position.HUD && wasShowing)
            {
                PopupEvents.RaiseCloseEvent(PopupType.GainedXPNotification);
            }
        }
    }

    [RishValueType]
    public struct XPNotificationsProps
    {
        public XPNotifications.Position position;
    }

    [RishValueType]
    public struct XPNotificationsState
    {
        public bool show;
        public RishList<NotificationDetails> notifications;
        public NotificationDetails? currentNotification;
    }

    [RishValueType]
    public struct NotificationDetails
    {
        public int skillId;
        public int startValue;
        public int targetValue;
    }

}
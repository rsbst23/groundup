// The API's numbers (EventStatus and DeliveryStatus in api/events.ts, which imports the filters built from these)
const statusLabels: Record<number, string> = { 0: 'Waiting', 1: 'Delivered', 2: 'Failed' };
const deliveryLabels: Record<number, string> = { 0: 'Waiting', 1: 'Delivered', 2: 'Failed', 3: 'Dismissed' };

/** An event's status in words. */
export const eventStatusLabel = (status: number) => statusLabels[status] ?? String(status);

/** A delivery's status in words. */
export const deliveryStatusLabel = (status: number) => deliveryLabels[status] ?? String(status);

/** The event statuses, for the Status filter. */
export const eventStatusOptions = [0, 1, 2].map((value) => ({ value: String(value), label: eventStatusLabel(value) }));

const entityEvent = /^GroundUp\.Events\.Entity(Created|Updated|Deleted)Event<(?:[\w.]+\.)?(\w+?)(?:Dto)?>$/;

/**
 * An event type in words (GU-125): `GroundUp.Events.EntityUpdatedEvent<ProjectTracker.Api.Dtos.IssueDto>` is
 * "Issue updated"; another type is its name without the namespace.
 */
export function eventTypeLabel(type: string): string {
  const entity = entityEvent.exec(type);
  if (entity) {
    return `${entity[2]} ${entity[1]!.toLowerCase()}`;
  }
  const generic = type.indexOf('<');
  const name = generic >= 0 ? type.slice(0, generic) : type;
  return name.slice(name.lastIndexOf('.') + 1);
}

/** A listener's type in words: its name without the namespace. */
export function listenerLabel(listener: string): string {
  return listener.slice(listener.lastIndexOf('.') + 1).replace(/^.*\+/, '');
}
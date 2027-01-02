import type { Look } from '../look';
import { boat, outdoors } from './groups';
import { camp, house } from './nights';
import type { Premises } from './plan';
import { hall, salon, shop, studio, workshop } from './rooms';
import { stand } from './stands';

export type { Premises, Spot } from './plan';

/** Builds the premises for a look. A new kind needs a line here, and one in Look.cs. */
export function buildPremises(look: Look, servers: number, places: number): Premises {
  switch (look.premises) {
    case 'Shop':
      return shop(look, servers, places);
    case 'Salon':
      return salon(look, servers);
    case 'Studio':
      return studio(look, places);
    case 'Hall':
      return hall(look, places);
    case 'Boat':
      return boat(look, places);
    case 'Outdoors':
      return outdoors(look, places);
    case 'Workshop':
      return workshop(look, servers);
    case 'Camp':
    case 'Cabins':
      return camp(look, places);
    case 'House':
    case 'Lighthouse':
      return house(look, places);
    default:
      return stand(look, servers, places);
  }
}

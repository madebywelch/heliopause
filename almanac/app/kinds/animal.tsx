import { Animal, isAnimal } from "../animals";

export default function AnimalDrawings({ id }: { id: string }) {
  return isAnimal(id) ? <Animal id={id} /> : null;
}

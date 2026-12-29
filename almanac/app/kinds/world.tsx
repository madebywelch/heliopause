import { FoodWeb } from "../animals";
import { Climate } from "../drawings";

export default function World({ id }: { id: string }) {
  return (
    <>
      <Climate id={id} />
      {id === "vesper" && <FoodWeb />}
    </>
  );
}

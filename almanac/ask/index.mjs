import book from "../out/almanac.json";
import { createWorker } from "./worker";

export default createWorker(book);

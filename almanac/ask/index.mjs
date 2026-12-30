import book from "../out/almanac/almanac.json";
import guide from "./guide.json";
import { createWorker } from "./worker";

export default createWorker(book, guide);

import { createContext, useContext } from "react";

export const GalleryAccess = createContext(false);
export const useUnlocked = () => useContext(GalleryAccess);

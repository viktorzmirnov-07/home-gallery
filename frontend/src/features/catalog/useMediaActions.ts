import {
  useMetadataMutation,
  useTrashMutation,
  errorText,
} from "../../app/api";
import { useAppDispatch, notice } from "../../app/store";
import type { MediaItem } from "./types";
export const useMediaActions = () => {
  const dispatch = useAppDispatch(),
    [update, updating] = useMetadataMutation(),
    [trash, trashing] = useTrashMutation();
  const favorite = async (item: MediaItem) => {
    try {
      await update({ id: item.id, favorite: !item.favorite }).unwrap();
    } catch (e) {
      dispatch(notice({ text: errorText(e), error: true }));
    }
  };
  const remove = async (item: MediaItem) => {
    try {
      const { token } = await trash(item.id).unwrap();
      dispatch(notice({ text: item.name + " moved to trash", token }));
      return true;
    } catch (e) {
      dispatch(notice({ text: errorText(e), error: true }));
      return false;
    }
  };
  return { favorite, remove, busy: updating.isLoading || trashing.isLoading };
};
